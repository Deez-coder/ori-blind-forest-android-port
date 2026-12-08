// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.ParticleRenderer (class 26): material, billboard/stretch mode, sorting,
// UV sheet animation. Configures the ParticleSystemRenderer that ParticleEmitter created.
//
// Runs before the game's scripts and sets the renderer up in Awake: the legacy ParticleRenderer was a real
// Renderer saved in the scene, so game code that collects renderers when it wakes up (TransparencyAnimator,
// which keeps the prologue storm invisible on the title screen) must find this one with its material already set.
// It is set up once only: a second pass would put the original material back over the instance such code fades.
using UnityEngine;

[DefaultExecutionOrder(-10000)]
[AddComponentMenu("OriPort/Legacy/Particle Renderer")]
[RequireComponent(typeof(ParticleEmitter))]
public class ParticleRenderer : MonoBehaviour
{
    // Legacy ParticleRenderMode values as serialized.
    const int Billboard = 0, Stretch = 3, SortedBillboard = 2, HorizontalBillboard = 4, VerticalBillboard = 5;

    // m_Enabled is Behaviour's own serialized field (the converter keeps the legacy value there).
    [SerializeField] Material[] m_Materials;
    [SerializeField] int m_SortingLayerID;
    [SerializeField] int m_SortingOrder;
    [SerializeField] int m_StretchParticles;
    [SerializeField] float m_LengthScale = 2f;
    [SerializeField] float m_VelocityScale;
    [SerializeField] float m_CameraVelocityScale;
    [SerializeField] float m_MaxParticleSize = 0.25f;
    [SerializeField] int m_UVAnimationXTile = 1;
    [SerializeField] int m_UVAnimationYTile = 1;
    [SerializeField] float m_UVAnimationCycles;

    ParticleSystemRenderer m_Renderer;

    public Material material
    {
        get => m_Materials != null && m_Materials.Length > 0 ? m_Materials[0] : null;
        set { m_Materials = new[] { value }; Apply(); }
    }
    public Material sharedMaterial { get => material; set => material = value; }

    void Awake() => Apply();

    void OnEnable() { if (m_Renderer != null) m_Renderer.enabled = true; }
    void OnDisable() { if (m_Renderer != null) m_Renderer.enabled = false; }

    void Apply()
    {
        var emitter = GetComponent<ParticleEmitter>();
        if (emitter == null) return;
        var ps = emitter.System;
        m_Renderer = ps.GetComponent<ParticleSystemRenderer>();
        m_Renderer.enabled = isActiveAndEnabled;
        m_Renderer.sharedMaterial = material;
        m_Renderer.sortingLayerID = m_SortingLayerID;
        m_Renderer.sortingOrder = m_SortingOrder;
        m_Renderer.maxParticleSize = m_MaxParticleSize;
        m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m_Renderer.receiveShadows = false;

        switch (m_StretchParticles)
        {
            case Stretch:
                m_Renderer.renderMode = ParticleSystemRenderMode.Stretch;
                m_Renderer.lengthScale = m_LengthScale;
                m_Renderer.velocityScale = m_VelocityScale;
                m_Renderer.cameraVelocityScale = m_CameraVelocityScale;
                break;
            case HorizontalBillboard: m_Renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard; break;
            case VerticalBillboard: m_Renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard; break;
            case SortedBillboard:
                m_Renderer.renderMode = ParticleSystemRenderMode.Billboard;
                m_Renderer.sortMode = ParticleSystemSortMode.Distance;
                break;
            default: m_Renderer.renderMode = ParticleSystemRenderMode.Billboard; break;
        }

        var sheet = ps.textureSheetAnimation;
        sheet.enabled = m_UVAnimationXTile > 1 || m_UVAnimationYTile > 1;
        if (sheet.enabled)
        {
            sheet.numTilesX = Mathf.Max(1, m_UVAnimationXTile);
            sheet.numTilesY = Mathf.Max(1, m_UVAnimationYTile);
            if (m_UVAnimationCycles > 0f)
            {
                sheet.cycleCount = Mathf.Max(1, Mathf.RoundToInt(m_UVAnimationCycles));
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            }
            else
            {
                // ? cycles = 0: each particle keeps one random tile for its whole life.
                int frames = sheet.numTilesX * sheet.numTilesY;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, frames - 1);
            }
        }
    }
}
