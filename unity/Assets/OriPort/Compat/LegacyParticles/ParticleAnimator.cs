// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.ParticleAnimator (class 12): colour over life, forces, damping, growth,
// auto-destruct. Mapped onto ParticleSystem modules once, in Start, so the per-frame cost is the
// ParticleSystem's own (native) simulation.
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/Particle Animator")]
[RequireComponent(typeof(ParticleEmitter))]
public class ParticleAnimator : MonoBehaviour
{
    [SerializeField] bool m_DoesAnimateColor = true;
    [SerializeField] Color32[] m_ColorAnimation = new Color32[5];
    [SerializeField] Vector3 m_WorldRotationAxis;
    [SerializeField] Vector3 m_LocalRotationAxis;
    [SerializeField] float m_SizeGrow;
    [SerializeField] Vector3 m_RndForce;
    [SerializeField] Vector3 m_Force;
    [SerializeField] float m_Damping = 1f;
    [SerializeField] bool m_StopSimulation;
    [SerializeField] bool m_Autodestruct;

    ParticleEmitter m_Emitter;
    bool m_HadParticles;

    public bool doesAnimateColor { get => m_DoesAnimateColor; set { m_DoesAnimateColor = value; Apply(); } }
    public Vector3 force { get => m_Force; set { m_Force = value; Apply(); } }
    public float damping { get => m_Damping; set { m_Damping = value; Apply(); } }
    public bool autodestruct { get => m_Autodestruct; set => m_Autodestruct = value; }

    void Start()
    {
        m_Emitter = GetComponent<ParticleEmitter>();
        Apply();
    }

    void Apply()
    {
        if (m_Emitter == null) return;
        var ps = m_Emitter.System;

        var col = ps.colorOverLifetime;
        col.enabled = m_DoesAnimateColor && m_ColorAnimation != null && m_ColorAnimation.Length > 0;
        if (col.enabled)
        {
            int n = Mathf.Min(m_ColorAnimation.Length, 8);
            var ck = new GradientColorKey[n];
            var ak = new GradientAlphaKey[n];
            for (int i = 0; i < n; i++)
            {
                float t = n == 1 ? 0f : i / (float)(n - 1);
                Color c = m_ColorAnimation[i];
                ck[i] = new GradientColorKey(c, t);
                ak[i] = new GradientAlphaKey(c.a, t);
            }
            var g = new Gradient();
            g.SetKeys(ck, ak);
            col.color = g;
        }

        var force = ps.forceOverLifetime;
        force.enabled = m_Force != Vector3.zero || m_RndForce != Vector3.zero;
        if (force.enabled)
        {
            force.space = ParticleSystemSimulationSpace.World;
            force.x = new ParticleSystem.MinMaxCurve(m_Force.x - m_RndForce.x, m_Force.x + m_RndForce.x);
            force.y = new ParticleSystem.MinMaxCurve(m_Force.y - m_RndForce.y, m_Force.y + m_RndForce.y);
            force.z = new ParticleSystem.MinMaxCurve(m_Force.z - m_RndForce.z, m_Force.z + m_RndForce.z);
            force.randomized = m_RndForce != Vector3.zero;
        }

        // ? Damping: legacy multiplies velocity by `damping` per second; drag d gives v *= exp(-d t),
        // so d = -ln(damping).
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = m_Damping < 0.999f;
        if (limit.enabled)
        {
            limit.limit = float.PositiveInfinity;
            limit.drag = -Mathf.Log(Mathf.Max(m_Damping, 1e-4f));
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        // ? Size growth: legacy adds sizeGrow x the start size per second (community measurement: size 100 with
        // sizeGrow 0.5 is 150 after one second), not compounding: exp() made the jump dust 17x its size, not ~4x.
        var size = ps.sizeOverLifetime;
        size.enabled = Mathf.Abs(m_SizeGrow) > 1e-4f;
        if (size.enabled)
        {
            // Curve time is normalised per particle; use the mean lifetime for the end value.
            var lifeCurve = ps.main.startLifetime;
            float life = Mathf.Max(0.01f, 0.5f * (lifeCurve.constantMin + lifeCurve.constantMax));
            float end = Mathf.Max(0f, 1f + m_SizeGrow * life);
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, end));
            size.sizeMultiplier = 1f;
        }

        var main = ps.main;
        main.simulationSpeed = m_StopSimulation ? 0f : 1f;
    }

    void LateUpdate()
    {
        if (!m_Autodestruct || m_Emitter == null) return;
        int n = m_Emitter.particleCount;
        if (n > 0) m_HadParticles = true;
        else if (m_HadParticles) Destroy(gameObject);
    }
}
