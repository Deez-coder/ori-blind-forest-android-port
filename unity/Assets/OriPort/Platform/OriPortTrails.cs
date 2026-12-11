// OriPort platform layer. GPL-3.0-or-later.
// The game's TrailRenderer.time = value comes here (converter/Spike/IlBehaviour.cs). 0 is its way of wiping a trail, which 2022 does
// with Clear(): otherwise a shot taken from the pool can draw a beam from where it last was.
using UnityEngine;

public static class OriPortTrails
{
    public static void SetTime(TrailRenderer trail, float time)
    {
        bool wiped = trail.time <= 0f;       // it may have moved since: what it drew meanwhile goes too
        trail.time = time;
        if (time <= 0f || wiped) trail.Clear();
    }
}
