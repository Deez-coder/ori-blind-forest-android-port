// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.WorldParticleCollider (class 76): legacy particles bouncing off world colliders.
// Mapped onto the ParticleSystem collision module.
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/World Particle Collider")]
[RequireComponent(typeof(ParticleEmitter))]
public class WorldParticleCollider : MonoBehaviour
{
    [SerializeField] float m_BounceFactor = 0.5f;
    [SerializeField] float m_CollisionEnergyLoss;
    [SerializeField] LayerMask m_CollidesWith = ~0;
    [SerializeField] bool m_SendCollisionMessage;
    [SerializeField] float m_MinKillVelocity;

    /// <summary>Set by the graphics settings: world collision is one of the costlier particle features on phones.</summary>
    public static ParticleSystemCollisionQuality Quality = ParticleSystemCollisionQuality.Medium;

    public float bounceFactor { get => m_BounceFactor; set { m_BounceFactor = value; Apply(); } }
    public float collisionEnergyLoss { get => m_CollisionEnergyLoss; set { m_CollisionEnergyLoss = value; Apply(); } }

    void Start() => Apply();

    void Apply()
    {
        var emitter = GetComponent<ParticleEmitter>();
        if (emitter == null) return;
        var ps = emitter.System;
        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.bounce = m_BounceFactor;
        col.dampen = 0f;
        // ? Legacy energy loss is in seconds of life per hit; the module wants a fraction of the start lifetime.
        float life = Mathf.Max(0.01f, (emitter.minEnergy + emitter.maxEnergy) * 0.5f);
        col.lifetimeLoss = Mathf.Clamp01(m_CollisionEnergyLoss / life);
        col.collidesWith = m_CollidesWith;
        col.minKillSpeed = m_MinKillVelocity;
        col.sendCollisionMessages = m_SendCollisionMessage;
        col.quality = Quality;
    }
}
