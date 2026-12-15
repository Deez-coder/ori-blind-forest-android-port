// OriPort platform layer. GPL-3.0-or-later.
// For bug reports about effects that shouldn't be there: when the player pauses, the log lists the particle effects on the screen (name, area, place
// from Ori, material), so "white streaks that keep pouring" comes with the effect's name.
using System.Collections.Generic;
using UnityEngine;

public static class OriPortOnScreen
{
    static float s_Next;
    static int s_Lists;

    public static void Log(Vector3 ori)
    {
        if (s_Lists >= 25 || Time.realtimeSinceStartup < s_Next) return;
        s_Next = Time.realtimeSinceStartup + 5f; s_Lists++;
        var seen = new List<KeyValuePair<float, string>>();
        foreach (var ps in Object.FindObjectsOfType<ParticleSystem>())
        {
            var r = ps.GetComponent<Renderer>();
            if (ps.particleCount == 0 || r == null || !r.enabled || !r.isVisible) continue;
            Vector3 d = ps.transform.position - ori, c = r.bounds.center - ori, s = r.bounds.size;
            string path = ps.name;
            var t = ps.transform.parent;
            for (int i = 0; i < 4 && t != null; i++, t = t.parent) path = t.name + "/" + path;
            seen.Add(new KeyValuePair<float, string>(((Vector2)c).magnitude, path + " [" + ps.gameObject.scene.name + "] " + ps.particleCount + " particles, at " + P(d) + ", drawn around " + P(c)
                     + " size " + P(s) + (ps.isEmitting ? "" : ", not emitting") + ", " + (r.sharedMaterial == null ? "no material" : r.sharedMaterial.name)));
        }
        seen.Sort((a, b) => a.Key.CompareTo(b.Key));
        Debug.Log("[OriPort] paused: " + seen.Count + " particle effects on the screen, Ori at " + P(ori) + " (places are from Ori)");
        for (int i = 0; i < seen.Count && i < 40; i++) Debug.Log("[OriPort]   " + seen[i].Value);
    }
    static string P(Vector3 v) { return "(" + v.x.ToString("0.0") + ", " + v.y.ToString("0.0") + ", " + v.z.ToString("0.0") + ")"; }
}
