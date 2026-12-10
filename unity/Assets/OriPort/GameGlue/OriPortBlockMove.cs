// OriPort game glue. GPL-3.0-or-later.
// Moves a push block Ori is holding, without forces: the block is kinematic meanwhile (OriPortBlocks.cs).
using UnityEngine;

public static class OriPortBlockMove
{
    const float Skin = 0.02f, Lift = 0.25f, Drop = 0.3f;

    /// <summary>One step of dx along the ground. False when there is no ground under it any more. ignore: Ori.</summary>
    public static bool Step(Rigidbody body, float dx, Transform ignore)
    {
        var t = body.transform;
        var start = t.position;
        float lift = Mathf.Abs(dx) > 0.0001f ? Free(body, Vector3.up, Lift, ignore, true) : 0f;
        if (lift > 0f) Put(t, start + Vector3.up * lift);
        if (dx != 0f)
        {
            float far = Free(body, new Vector3(Mathf.Sign(dx), 0f, 0f), Mathf.Abs(dx), ignore, false);
            Put(t, t.position + new Vector3(Mathf.Sign(dx) * far, 0f, 0f));
        }
        float hit;
        if (!Hit(body, Vector3.down, lift + Drop, ignore, false, out hit))
        {
            // Nothing to stand on: no lift, so a fall starts from the block's own height.
            Put(t, new Vector3(t.position.x, start.y, start.z));
            return false;
        }
        Put(t, t.position + Vector3.down * Mathf.Max(0f, hit - Skin));
        return true;
    }

    static float Free(Rigidbody body, Vector3 dir, float length, Transform ignore, bool out_)
    {
        float hit;
        return Hit(body, dir, length + Skin, ignore, out_, out hit) ? Mathf.Max(0f, hit - Skin) : length;
    }

    // skipTouching: what the block already touches doesn't count (it can rest a hair inside the ground).
    static bool Hit(Rigidbody body, Vector3 dir, float length, Transform ignore, bool skipTouching, out float distance)
    {
        distance = float.MaxValue;
        var hits = body.SweepTestAll(dir, length, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (ignore != null && hits[i].collider.transform.IsChildOf(ignore)) continue;
            if (skipTouching && hits[i].distance <= 0f) continue;
            if (hits[i].distance < distance) distance = hits[i].distance;
        }
        return distance != float.MaxValue;
    }

    static void Put(Transform t, Vector3 p) { t.position = p; Physics.SyncTransforms(); }
}
