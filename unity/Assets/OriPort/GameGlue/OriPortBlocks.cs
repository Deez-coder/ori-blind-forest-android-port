// OriPort game glue. GPL-3.0-or-later.
// Push blocks: a tester's block fell through the ground the moment it was grabbed, and its position turned into NaN (cause unknown:
// docs/knowledge/the-game.md). So while Ori holds one, the game's forces do nothing to it (it is kinematic) and OriPortBlockMove moves it.
// Runs after SeinLogicCycle (execution order -12), where the game grabs, pushes and releases.
using Game;
using UnityEngine;

public class OriPortBlocks : MonoBehaviour
{
    public static void Install()
    {
        var go = new GameObject("OriPort blocks");
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortBlocks>();
    }

    // Off: the tester's block was fine with a new save, so the game moves blocks itself and this only logs. true brings the fix back.
    static readonly bool Move = false;

    PushPullBlock m_held;
    int m_logged;
    bool m_failed;

    void FixedUpdate()
    {
        try { Tick(); }
        catch (System.Exception e) { if (!m_failed) { m_failed = true; Debug.LogError("[OriPort] blocks: " + e); } }
    }

    void Tick()
    {
        var sein = Characters.Sein;
        var grab = sein != null ? sein.Abilities.GrabBlock : null;
        bool grabbing = grab != null && grab.IsGrabbing;
        if (m_held != null && !(grabbing && m_held.IsGrabbed)) LetGo(0f);
        if (m_held == null)
        {
            if (!ReferenceEquals(m_held, null)) { if (Move) PushPullBlock.All.Remove(m_held); if (Move) Targets.Attackables.Remove(m_held); m_held = null; }   // its area is gone
            if (!grabbing) return;
            for (int i = 0; i < PushPullBlock.All.Count; i++) if (PushPullBlock.All[i].IsGrabbed) { Hold(PushPullBlock.All[i]); break; }
            if (m_held == null) return;
        }
        if (!Move || sein.IsSuspended || m_held.IsSuspended) return;
        var body = m_held.GetComponent<Rigidbody>();
        body.isKinematic = true;
        var walk = sein.PlatformBehaviour.LeftRightMovement;
        float dx = walk.HorizontalInput * walk.CurrentSettings.Ground.MaxSpeed * Time.deltaTime;
        if (float.IsNaN(dx) || float.IsInfinity(dx)) dx = 0f;
        // As a block that isn't held: the layer it has while held is one thing that could have made it fall.
        int layer = m_held.gameObject.layer;
        m_held.gameObject.layer = 0;
        bool onGround = OriPortBlockMove.Step(body, dx, sein.transform);
        m_held.gameObject.layer = layer;
        if (onGround) return;
        grab.OnRestoreCheckpoint();     // the game's "let go now"
        LetGo(dx / Time.deltaTime);
    }

    void Hold(PushPullBlock block)
    {
        m_held = block;
        Note("held", block);
        if (!Move) return;
        block.enabled = false;          // its FixedUpdate would make it dynamic again; the game still has to find it:
        PushPullBlock.All.Add(block);
        Targets.Attackables.Add(block);
        block.GetComponent<Rigidbody>().isKinematic = true;
    }

    void LetGo(float speed)
    {
        var block = m_held;
        m_held = null;
        if (!Move) { Note("let go", block); return; }
        PushPullBlock.All.Remove(block);
        Targets.Attackables.Remove(block);
        block.enabled = true;
        var body = block.GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.velocity = new Vector3(speed, 0f, 0f);
        body.angularVelocity = Vector3.zero;
        Note("let go", block);
    }

    void Note(string what, PushPullBlock b)
    {
        if (m_logged++ >= 60) return;
        var r = b.GetComponent<Rigidbody>();
        Debug.Log("[OriPort] block " + what + ": " + b.gameObject.scene.name + " at " + b.transform.position.ToString("F2") + ", speed " + r.velocity.ToString("F2") +
                  ", layer " + b.gameObject.layer + ", kinematic " + r.isKinematic);
    }
}
