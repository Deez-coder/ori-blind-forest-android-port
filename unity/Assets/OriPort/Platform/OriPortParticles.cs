// OriPort platform layer. GPL-3.0-or-later.
// Particles: the game's ParticleSystem.emissionRate = value comes here (converter/Spike/CodeUpdate.cs). In Unity 5.3 it only scaled the rate;
// 2022's replaces the rate's curve, so an effect that bursts and stops would go on.
// The launcher's Particles setting (graphics.ini "particles": full, reduced, low) thins every effect: fewer particles to move and to draw,
// which helps both the processor and the graphics chip. Sizes, colours and lifetimes stay as the game made them.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriPortParticles
{
    public static float Density = 1f;
    static readonly HashSet<int> s_Done = new HashSet<int>();
    static readonly List<ParticleSystem> s_Found = new List<ParticleSystem>();

    public static void SetRate(ParticleSystem particles, float rate)
    {
        var emission = particles.emission;
        emission.rateOverTimeMultiplier = rate * Density;
    }

    public static float DensityOf(string setting) => setting == "low" ? 0.35f : setting == "reduced" ? 0.6f : 1f;

    /// <summary>At start, from graphics.ini.</summary>
    public static void Setup(string setting)
    {
        Density = DensityOf((setting ?? "full").Trim().ToLowerInvariant());
        ParticleEmitter.Density = Density;
        if (Density >= 0.999f) return;
        SceneManager.sceneLoaded += (scene, mode) => Thin(scene);
        Debug.Log("[OriPort] particles: " + setting + " (" + Mathf.RoundToInt(Density * 100f) + "% of the game's)");
    }

    // Every particle system of a scene once, when it loads. Effects made later from prefabs are thinned where the game sets their
    // rate (SetRate) and, for legacy ones, by ParticleEmitter.Density.
    static void Thin(Scene scene)
    {
        int n = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            root.GetComponentsInChildren(true, s_Found);
            foreach (var ps in s_Found)
            {
                if (ps == null || !s_Done.Add(ps.GetInstanceID())) continue;
                if (ps.GetComponent<ParticleEmitter>() != null) continue;      // legacy: driven by its emitter
                var e = ps.emission;
                e.rateOverTimeMultiplier *= Density;
                e.rateOverDistanceMultiplier *= Density;
                for (int i = 0; i < e.burstCount; i++)
                {
                    var b = e.GetBurst(i);
                    var c = b.count;
                    if (c.mode == ParticleSystemCurveMode.Constant) c.constant = Mathf.Max(1f, Mathf.Round(c.constant * Density));
                    else if (c.mode == ParticleSystemCurveMode.TwoConstants) { c.constantMin = Mathf.Round(c.constantMin * Density); c.constantMax = Mathf.Max(1f, Mathf.Round(c.constantMax * Density)); }
                    else c.curveMultiplier *= Density;
                    b.count = c;
                    e.SetBurst(i, b);
                }
                n++;
            }
        }
        s_Found.Clear();
        if (n > 0 && s_Logged++ < 20) Debug.Log("[OriPort] particles thinned in " + scene.name + ": " + n + " systems");
    }
    static int s_Logged;
}
