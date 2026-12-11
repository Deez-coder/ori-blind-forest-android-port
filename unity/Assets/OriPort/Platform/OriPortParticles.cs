// OriPort platform layer. GPL-3.0-or-later.
// The game's ParticleSystem.emissionRate = value comes here (converter/Spike/CodeUpdate.cs). In Unity 5.3 it only scaled the rate; 2022's
// replaces the rate's curve, so an effect that bursts and stops would go on.
using UnityEngine;

public static class OriPortParticles
{
    public static void SetRate(ParticleSystem particles, float rate)
    {
        var emission = particles.emission;
        emission.rateOverTimeMultiplier = rate;
    }
}
