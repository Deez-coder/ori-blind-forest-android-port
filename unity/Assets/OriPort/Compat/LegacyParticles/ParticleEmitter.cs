// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.ParticleEmitter (legacy particles, removed in Unity 2018.3).
//
// The builder rewrites every serialized EllipsoidParticleEmitter (class 15) into an
// EllipsoidParticleEmitter MonoBehaviour with these m_ fields (see builder/LegacyParticleConverter.cs).
// At runtime the emitter drives a ParticleSystem: this class decides when and where particles are born
// (legacy rules), and ParticleAnimator / ParticleRenderer configure how they move and look.
//
// Behaviour marked "?" in docs/knowledge/particles.md is a best reading of the legacy system and must be checked
// against the PC build (oracle) before it is trusted.
using UnityEngine;

[DefaultExecutionOrder(-10001)]   // before ParticleRenderer and the game's scripts (see ParticleRenderer)
public abstract class ParticleEmitter : MonoBehaviour
{
    /// <summary>The launcher's Particles setting (1 = as the game made it); set by OriPortParticles at start.</summary>
    public static float Density = 1f;

    [SerializeField] protected bool m_Emit = true;
    [SerializeField] protected float m_MinSize = 0.1f;
    [SerializeField] protected float m_MaxSize = 0.1f;
    [SerializeField] protected float m_MinEnergy = 3f;
    [SerializeField] protected float m_MaxEnergy = 3f;
    [SerializeField] protected float m_MinEmission = 50f;
    [SerializeField] protected float m_MaxEmission = 50f;
    [SerializeField] protected Vector3 m_WorldVelocity;
    [SerializeField] protected Vector3 m_LocalVelocity;
    [SerializeField] protected Vector3 m_RndVelocity;
    [SerializeField] protected float m_EmitterVelocityScale = 0.05f;
    [SerializeField] protected Vector3 m_TangentVelocity;
    [SerializeField] protected float m_AngularVelocity;
    [SerializeField] protected float m_RndAngularVelocity;
    [SerializeField] protected bool m_RndRotation;
    [SerializeField] protected bool m_UseWorldSpace = true;
    [SerializeField] protected bool m_OneShot;

    ParticleSystem m_System;
    float m_EmitAccumulator;
    Vector3 m_LastPosition;
    bool m_WasEmitting, m_WasEmpty;
    static ParticleSystem.Particle[] s_Buffer = new ParticleSystem.Particle[256];

    // ---- Legacy API used by the game ----

    public bool emit { get => m_Emit; set => m_Emit = value; }
    public float minSize { get => m_MinSize; set => m_MinSize = value; }
    public float maxSize { get => m_MaxSize; set => m_MaxSize = value; }
    public float minEnergy { get => m_MinEnergy; set { m_MinEnergy = value; ApplyMain(); } }
    public float maxEnergy { get => m_MaxEnergy; set { m_MaxEnergy = value; ApplyMain(); } }
    public float minEmission { get => m_MinEmission; set => m_MinEmission = value; }
    public float maxEmission { get => m_MaxEmission; set => m_MaxEmission = value; }
    public Vector3 worldVelocity { get => m_WorldVelocity; set => m_WorldVelocity = value; }
    public Vector3 localVelocity { get => m_LocalVelocity; set => m_LocalVelocity = value; }
    public Vector3 rndVelocity { get => m_RndVelocity; set => m_RndVelocity = value; }
    public bool useWorldSpace { get => m_UseWorldSpace; set { m_UseWorldSpace = value; ApplyMain(); } }

    public int particleCount => System.particleCount;

    public void Emit() => Emit(Mathf.RoundToInt(Random.Range(m_MinEmission, m_MaxEmission)));

    public void Emit(int count)
    {
        for (int i = 0; i < count; i++) EmitOne();
    }

    public void ClearParticles() => System.Clear();

    public Particle[] particles
    {
        get
        {
            var ps = System;
            int n = ps.particleCount;
            EnsureBuffer(n);
            ps.GetParticles(s_Buffer, n);
            var result = new Particle[n];
            for (int i = 0; i < n; i++)
            {
                var p = s_Buffer[i];
                result[i] = new Particle
                {
                    position = p.position,
                    velocity = p.velocity,
                    energy = p.remainingLifetime,
                    startEnergy = p.startLifetime,
                    size = p.startSize,
                    rotation = p.rotation,
                    angularVelocity = p.angularVelocity,
                    color = p.startColor,
                };
            }
            return result;
        }
        set
        {
            var ps = System;
            int n = value?.Length ?? 0;
            EnsureBuffer(n);
            for (int i = 0; i < n; i++)
            {
                var src = value[i];
                s_Buffer[i] = new ParticleSystem.Particle
                {
                    position = src.position,
                    velocity = src.velocity,
                    remainingLifetime = src.energy,
                    startLifetime = src.startEnergy,
                    startSize = src.size,
                    rotation = src.rotation,
                    angularVelocity = src.angularVelocity,
                    startColor = src.color,
                };
            }
            ps.SetParticles(s_Buffer, n);
        }
    }

    // ---- Implementation ----

    public ParticleSystem System
    {
        get
        {
            if (m_System == null) Build();
            return m_System;
        }
    }

    protected virtual void Awake()
    {
        if (m_System == null) Build();
        m_LastPosition = transform.position;
    }

    // The game's pool (UberPoolManager) creates effects at the origin, hides them, and later moves them to where they
    // play before showing them again: without this the move counted as one frame of emitter speed, and debris with
    // emitterVelocityScale (footstep and jump specks) shot off at hundreds of units a second (phone run, 2026-12-09).
    protected virtual void OnEnable() => m_LastPosition = transform.position;

    void Build()
    {
        m_System = GetComponent<ParticleSystem>();
        if (m_System == null) m_System = gameObject.AddComponent<ParticleSystem>();
        m_System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var emission = m_System.emission;
        emission.enabled = false;          // emission is driven from Update, by legacy rules
        var shape = m_System.shape;
        shape.enabled = false;             // positions come from EmitOne
        ApplyMain();
        m_System.Play();
    }

    void ApplyMain()
    {
        if (m_System == null) return;
        var main = m_System.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startSpeed = 0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(m_MinEnergy, Mathf.Max(m_MinEnergy, m_MaxEnergy));
        main.simulationSpace = m_UseWorldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        // World space: EmitOne already places particles through the transform, and legacy sizes are world units
        // that ignore the emitter's scale (Hierarchy mode made the jump dust under a 3.7x / 7.4x scaled prefab a
        // screen-sized box on the phone). Shape mode scales only the (disabled) shape module, i.e. nothing.
        main.scalingMode = m_UseWorldSpace ? ParticleSystemScalingMode.Shape : ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 2000;
    }

    protected virtual void Update()
    {
        float dt = Time.deltaTime;
        Vector3 pos = transform.position;
        Vector3 emitterVelocity = dt > 0f ? (pos - m_LastPosition) / dt : Vector3.zero;
        m_LastPosition = pos;

        if (!m_Emit || !isActiveAndEnabled)
        {
            m_WasEmitting = false;
            return;
        }

        if (m_OneShot)
        {
            // ? Legacy one-shot: a whole burst when emitting starts, and again once the last burst has died.
            // Not in the first frame without particles: that is when autodestruct and the game's scripts end the effect. Bursting
            // at once, before they looked, replayed enemies' explosions over and over (tester report, 2026-12-11).
            bool empty = System.particleCount == 0, again = empty && m_WasEmpty;
            m_WasEmpty = empty;
            if (!m_WasEmitting || again)
            {
                m_WasEmpty = false;
                float want = Random.Range(m_MinEmission, m_MaxEmission);
                int count = want > 0f ? Mathf.Max(1, Mathf.RoundToInt(want * Density)) : 0;
                for (int i = 0; i < count; i++) EmitOne(emitterVelocity);
            }
        }
        else
        {
            m_EmitAccumulator += Random.Range(m_MinEmission, m_MaxEmission) * Density * dt;
            int count = (int)m_EmitAccumulator;
            m_EmitAccumulator -= count;
            for (int i = 0; i < count; i++) EmitOne(emitterVelocity);
        }
        m_WasEmitting = true;
    }

    void EmitOne() => EmitOne(Vector3.zero);

    void EmitOne(Vector3 emitterVelocity)
    {
        SamplePosition(out Vector3 localPos, out Vector3 localNormal);

        Vector3 localVel = m_LocalVelocity + TangentVelocity(localNormal);
        Vector3 rnd = new Vector3(
            Random.Range(-m_RndVelocity.x, m_RndVelocity.x),
            Random.Range(-m_RndVelocity.y, m_RndVelocity.y),
            Random.Range(-m_RndVelocity.z, m_RndVelocity.z));

        var p = new ParticleSystem.EmitParams();
        if (m_UseWorldSpace)
        {
            p.position = transform.TransformPoint(localPos);
            p.velocity = m_WorldVelocity + transform.TransformDirection(localVel) + rnd
                         + emitterVelocity * m_EmitterVelocityScale;
        }
        else
        {
            p.position = localPos;
            p.velocity = transform.InverseTransformDirection(m_WorldVelocity) + localVel + rnd;
        }
        p.startSize = Random.Range(m_MinSize, Mathf.Max(m_MinSize, m_MaxSize));
        p.startLifetime = Random.Range(m_MinEnergy, Mathf.Max(m_MinEnergy, m_MaxEnergy));
        p.rotation = m_RndRotation ? Random.Range(0f, 360f) : 0f;
        p.angularVelocity = m_AngularVelocity + Random.Range(-m_RndAngularVelocity, m_RndAngularVelocity);
        p.applyShapeToPosition = false;
        System.Emit(p, 1);
    }

    // ? Tangent velocity: x and y across the emitter's surface, z along its outward normal.
    Vector3 TangentVelocity(Vector3 normal)
    {
        if (m_TangentVelocity == Vector3.zero) return Vector3.zero;
        if (normal == Vector3.zero) normal = Vector3.forward;
        Vector3 t1 = Vector3.Cross(normal, Vector3.up);
        if (t1.sqrMagnitude < 1e-6f) t1 = Vector3.Cross(normal, Vector3.right);
        t1.Normalize();
        Vector3 t2 = Vector3.Cross(normal, t1);
        return t1 * m_TangentVelocity.x + t2 * m_TangentVelocity.y + normal * m_TangentVelocity.z;
    }

    protected abstract void SamplePosition(out Vector3 localPosition, out Vector3 localNormal);

    static void EnsureBuffer(int n)
    {
        if (s_Buffer.Length < n) s_Buffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
    }
}
