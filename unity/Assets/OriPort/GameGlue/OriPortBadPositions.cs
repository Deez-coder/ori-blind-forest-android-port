// OriPort game glue. GPL-3.0-or-later.
// Things with a rigidbody sometimes get a position that is not a number (cause unknown, docs/knowledge/the-game.md); it may upset the physics of
// things around it, and a save may keep it. Such a thing goes back to where it last was, or starts over, and the log says what it was doing.
// Characters, enemies, push blocks and ropes are looked at every physics step, everything else once a second (the search for them costs time). Also logs grabs near a block that
// don't work.
using System.Collections.Generic;
using Game;
using UnityEngine;

public class OriPortBadPositions : MonoBehaviour
{
    public static void Install()
    {
        Game.Checkpoint.Events.OnPostRestore.Add(() => { OriPortMark.Set("checkpoint restored"); Debug.Log("[OriPort] checkpoint restored"); });
        var go = new GameObject("OriPort bad positions");
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortBadPositions>();
    }

    sealed class Body
    {
        public Rigidbody Rigid;
        public Transform Transform;
        public PlatformMovement Move;
        public PushPullBlock Block;
        public PhysicalSystemManager System;    // a rope and what hangs on it: the game saves where its parts are
        public bool Known;                  // the rest is from when it was last good
        public Vector3 Position, Scale, Velocity, LocalPosition;
        public Quaternion Rotation, LocalRotation;
        public Vector2 Speed;
        public float Time;
    }

    readonly Dictionary<Rigidbody, Body> m_bodies = new Dictionary<Rigidbody, Body>();
    readonly List<Body> m_often = new List<Body>();
    readonly List<Rigidbody> m_gone = new List<Rigidbody>();
    readonly Dictionary<PhysicalSystemManager, int> m_resets = new Dictionary<PhysicalSystemManager, int>();
    readonly Dictionary<string, int> m_lines = new Dictionary<string, int>();
    float m_next, m_nextBlock;
    int m_logged, m_grabs, m_blockLines;
    bool m_failed;

    // For the log: where the scene manager is looking when a scene is asked for (it loads what lies under the camera's target), and the game state.
    // Some scenes far from Ori (the Sunken Glades intro ones) come in about 4 s after every checkpoint restore. At most 80 lines.
    float m_askSeen = -1f;
    int m_asks;
    void LookAtSceneAsks()
    {
        if (OriPortMark.When == m_askSeen || OriPortMark.What == null || !OriPortMark.What.StartsWith("asking for ")) return;
        m_askSeen = OriPortMark.When;
        if (m_asks++ >= 80) return;
        var cam = UI.Cameras.Current;
        var m = Core.Scenes.Manager;
        var sein = Characters.Sein;
        var state = GameStateMachine.Instance;
        Debug.Log("[OriPort] " + OriPortMark.What + ": camera target " + (m == null ? "?" : m.CurrentCameraTargetPositionExtrapolated.ToString("0")) +
                  (cam == null ? ", no camera" : cam.Target == null ? ", camera has no target" : ", camera on " + cam.Target.name + " at " + ((Vector2)cam.Target.position).ToString("0")) +
                  ", Ori at " + (sein == null ? "?" : ((Vector2)sein.Position).ToString("0")) + ", state " + (state == null ? "?" : state.CurrentState.ToString()));
    }

    // For the log: when Ori dies (health reaches 0), so slow frames after it say so.
    bool m_dead;
    void LookAtDeath()
    {
        var sein = Game.Characters.Sein;
        if (sein == null || sein.Mortality == null || sein.Mortality.Health == null) return;
        bool dead = sein.Mortality.Health.Amount <= 0f;
        if (dead && !m_dead) { OriPortMark.Set("Ori died"); Debug.Log("[OriPort] Ori died"); }
        m_dead = dead;
    }

    void FixedUpdate()
    {
        if (m_failed) return;
        try
        {
            if (Time.unscaledTime >= m_next) { m_next = Time.unscaledTime + 1f; LookAtAll(); }
            else for (int i = 0; i < m_often.Count; i++) if (m_often[i].Rigid != null) Look(m_often[i]);
            LookAtLight();
            LookAtBlocks();
        }
        catch (System.Exception e) { m_failed = true; Debug.LogError("[OriPort] bad positions: " + e); }
        // Only for the log: kept apart, so a problem here can't stop the checks above.
        if (m_logFailed) return;
        try { LookAtDeath(); LookAtSceneAsks(); }
        catch (System.Exception e) { m_logFailed = true; Debug.LogError("[OriPort] death and scene log lines stopped: " + e); }
    }
    bool m_logFailed;

    void LookAtAll()
    {
        m_gone.Clear();
        foreach (var k in m_bodies.Keys) if (k == null) m_gone.Add(k);
        for (int i = 0; i < m_gone.Count; i++) m_bodies.Remove(m_gone[i]);

        m_often.Clear();
        var all = Object.FindObjectsOfType(typeof(Rigidbody));
        for (int i = 0; i < all.Length; i++)
        {
            var rigid = (Rigidbody)all[i];
            Body b;
            if (!m_bodies.TryGetValue(rigid, out b))
                m_bodies[rigid] = b = new Body { Rigid = rigid, Transform = rigid.transform, Move = rigid.GetComponent<PlatformMovement>(), Block = rigid.GetComponent<PushPullBlock>(), System = rigid.GetComponentInParent<PhysicalSystemManager>() };
            if (b.Move != null || b.Block != null || b.System != null || rigid.transform.parent != null && rigid.transform.parent.GetComponentInParent<Rigidbody>() != null) m_often.Add(b);
        }
        foreach (var b in m_bodies.Values) if (b.Rigid != null && b.Rigid.gameObject.activeInHierarchy) Look(b);
    }

    // Sein flies after what it aims at, keeps a bad number for good, and its shots would carry it on (Damage.Force).
    void LookAtLight()
    {
        var light = Characters.Ori;
        if (light == null || Characters.Sein == null) return;
        Vector3 p = light.transform.position;
        if (Fine(p) && Fine(light.TargetOffsetAttack) || !Fine(Characters.Sein.Position)) return;
        Log("Sein", "position " + p + ", attack offset " + light.TargetOffsetAttack + ", state " + light.CurrentState + "; put back to Ori");
        if (!Fine(light.TargetOffsetAttack)) light.TargetOffsetAttack = Vector3.zero;
        if (!Fine(p)) light.transform.position = Characters.Sein.Position;
    }

    // The game's "back to the start" for a rope. One that keeps breaking stops moving instead.
    void Reset(PhysicalSystemManager system)
    {
        int n;
        m_resets.TryGetValue(system, out n);
        m_resets[system] = ++n;
        system.ResetPhysicalSystemToTheOriginalState();
        if (n <= 5) return;
        var parts = system.GetComponentsInChildren<Rigidbody>();
        for (int i = 0; i < parts.Length; i++) parts[i].isKinematic = true;
        if (n == 6) Debug.LogWarning("[OriPort] bad position: " + Path(system.transform) + " keeps breaking, stands still now");
    }

    void Look(Body b)
    {
        var t = b.Transform;
        Vector3 p = t.position, s = t.localScale, v = b.Rigid.velocity;
        var q = t.rotation;
        Vector2 speed = b.Move != null ? b.Move.LocalSpeed : Vector2.zero;
        if (Fine(p) && Fine(s) && Fine(v) && Fine(q.x + q.y + q.z + q.w) && Fine(speed.x + speed.y))
        {
            b.Known = true;
            b.LocalPosition = t.localPosition; b.LocalRotation = t.localRotation;
            b.Position = p; b.Scale = s; b.Rotation = q; b.Velocity = v; b.Speed = speed; b.Time = Time.unscaledTime;
            return;
        }
        string path = Path(t);
        string what = "position " + p + ", rotation " + q + ", scale " + s + ", velocity " + v + ", speed " + speed +
            ", kinematic " + b.Rigid.isKinematic;
        var m = b.Move;
        if (m != null) what += ", on ground " + m.Ground.IsOn + " " + m.GroundNormal + ", walls " + m.WallLeft.IsOn + " " + m.WallRight.IsOn + ", gravity angle " + m.GravityAngle;
        var entity = m as EntityPlatformingMovement;
        if (entity != null) what += ", kickback " + entity.Kickback.CurrentKickbackSpeed;
        if (b.Known) what += "; " + (Time.unscaledTime - b.Time).ToString("0.00") + " s ago: position " + b.Position.ToString("F2") + ", velocity " + b.Velocity.ToString("F2") + ", speed " + b.Speed.ToString("F2");

        if (b.System != null)
        {
            Reset(b.System);
            p = t.position;
            if (Fine(p)) { Log(path, what + "; rope reset"); return; }
        }
        Vector3 pp = t.parent != null ? t.parent.position : Vector3.zero;
        if (b.Rigid.isKinematic && t.parent != null && Fine(pp) && Fine(s))
        {
            // A part of something, carried by it.
            t.localPosition = b.Known ? b.LocalPosition : Vector3.zero;
            t.localRotation = b.Known ? b.LocalRotation : Quaternion.identity;
            Log(path, what + "; put back on its parent");
            return;
        }
        if (b.Known)
        {
            t.localScale = b.Scale;
            t.rotation = b.Rotation;
            t.position = b.Position;
        }
        else if (Respawn(b.Rigid.gameObject)) { Log(path, what + "; never good, started over"); return; }
        else if (b.Block != null)
        {
            t.rotation = Quaternion.identity;
            bool takes = b.Block.TakesDamage;
            b.Block.TakesDamage = true;     // the game's "back to the start" for blocks
            b.Block.OnRecieveDamage(new Damage(1000f, Vector2.zero, Vector3.zero, DamageType.Lava, gameObject));
            b.Block.TakesDamage = takes;
        }
        else { Log(path, what + "; never good, left alone"); return; }
        if (!b.Rigid.isKinematic) { b.Rigid.velocity = Vector3.zero; b.Rigid.angularVelocity = Vector3.zero; }
        if (m != null) { m.LocalSpeed = Vector2.zero; m.GroundNormal = Vector3.up; if (!Fine(m.GravityAngle)) m.GravityAngle = 0f; }
        if (entity != null) entity.Kickback.Stop();
        Log(path, what + (b.Known ? "; put back" : "; never good, back to its start"));
    }

    // An enemy whose placeholder is there: the game makes a new one.
    static bool Respawn(GameObject go)
    {
        for (int i = 0; i < RespawningPlaceholder.All.Count; i++)
        {
            var holder = RespawningPlaceholder.All[i];
            if (holder == null || holder.CurrentEntity == null) continue;
            var t = go.transform;
            while (t != null && t != holder.CurrentEntity.transform) t = t.parent;
            if (t == null) continue;
            holder.DestroyCurrentInstance();
            return true;
        }
        return false;
    }

    void LookAtBlocks()
    {
        var sein = Characters.Sein;
        if (sein == null || sein.IsSuspended) return;
        var grab = sein.Abilities.GrabBlock;
        if (grab == null || grab.IsGrabbing) return;
        bool pressed = Core.Input.Glide.OnPressed && m_grabs < 30;
        bool look = Time.unscaledTime >= m_nextBlock && m_blockLines < 40;
        if (!pressed && !look) return;
        for (int i = 0; i < PushPullBlock.All.Count; i++)
        {
            var block = PushPullBlock.All[i];
            if (block == null || Vector3.Distance(block.Position, sein.Position) > 4f) continue;
            var body = block.GetComponent<Rigidbody>();
            if (pressed) m_grabs++; else m_blockLines++;
            m_nextBlock = Time.unscaledTime + 3f;
            var move = sein.PlatformBehaviour.PlatformMovement;
            Debug.Log("[OriPort] " + (pressed ? "grab pressed, no block held" : "near a block") + ": " + block.gameObject.scene.name + ", Ori " + sein.Position.ToString("F2") + " on ground " + move.IsOnGround +
                ", in range " + grab.InRange + ", block " + block.Position.ToString("F2") + " " + block.transform.eulerAngles.z.ToString("0") + " deg, velocity " + body.velocity.ToString("F2") +
                ", kinematic " + body.isKinematic + ", asleep " + body.IsSleeping() + ", layer " + block.gameObject.layer + ", suspended " + block.IsSuspended);
            return;
        }
    }

    // The same thing only twice, so that one doesn't use up all lines.
    void Log(string path, string s)
    {
        int n;
        m_lines.TryGetValue(path, out n);
        m_lines[path] = n + 1;
        if (n < 2 && m_logged++ < 80) Debug.LogWarning("[OriPort] bad position: " + path + ": " + s);
    }

    static bool Fine(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
    static bool Fine(Vector3 v) { return Fine(v.x + v.y + v.z); }

    static string Path(Transform t)
    {
        string s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }
}
