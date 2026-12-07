// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.EllipsoidParticleEmitter (class 15). Particles are born inside an ellipsoid;
// m_MinEmitterRange (0..1) leaves an empty core, as a fraction of the radius.
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/Ellipsoid Particle Emitter")]
public class EllipsoidParticleEmitter : ParticleEmitter
{
    [SerializeField] Vector3 m_Ellipsoid = Vector3.one;
    [SerializeField] float m_MinEmitterRange;

    public Vector3 ellipsoid { get => m_Ellipsoid; set => m_Ellipsoid = value; }
    public float minEmitterRange { get => m_MinEmitterRange; set => m_MinEmitterRange = value; }

    protected override void SamplePosition(out Vector3 localPosition, out Vector3 localNormal)
    {
        Vector3 dir = Random.onUnitSphere;
        // ? Radius picked uniformly between the core and the surface.
        float r = Random.Range(Mathf.Clamp01(m_MinEmitterRange), 1f);
        Vector3 half = m_Ellipsoid * 0.5f;
        localPosition = Vector3.Scale(dir * r, half);
        localNormal = dir;
    }
}
