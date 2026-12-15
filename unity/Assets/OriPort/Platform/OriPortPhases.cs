// OriPort platform layer. GPL-3.0-or-later.
// Where the main thread's time goes, for the log: the game's steps (FixedUpdate and physics), its per-frame scripts, and drawing. Unity's own
// profiler does not run in a release build, so marks are put at the start and end of the player loop's phases.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

public static class OriPortPhases
{
    struct Mark { }

    static readonly Type[] Phases = { typeof(FixedUpdate), typeof(Update), typeof(PreLateUpdate), typeof(PostLateUpdate) };
    static readonly long[] s_From = new long[4], s_Sum = new long[4];
    static int s_Steps, s_Frames;
    static bool s_On;

    public static void Install()
    {
        try
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                int phase = Array.IndexOf(Phases, loop.subSystemList[i].type);
                if (phase < 0) continue;
                var list = new List<PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                list.Insert(0, new PlayerLoopSystem { type = typeof(Mark), updateDelegate = () => s_From[phase] = Stopwatch.GetTimestamp() });
                list.Add(new PlayerLoopSystem { type = typeof(Mark), updateDelegate = () => End(phase) });
                loop.subSystemList[i].subSystemList = list.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
            s_On = true;
        }
        catch (Exception e) { UnityEngine.Debug.LogWarning("[OriPort] no phase times: " + e.Message); }
    }

    static void End(int phase)
    {
        s_Sum[phase] += Stopwatch.GetTimestamp() - s_From[phase];
        if (phase == 0) s_Steps++; else if (phase == 3) s_Frames++;
    }

    /// <summary>", a frame: steps 8.1 ms (1.00), scripts 2.0, late 0.6, drawing and waiting 5.2" since the last call.</summary>
    public static string Text()
    {
        if (!s_On || s_Frames == 0) return "";
        double ms = 1000.0 / Stopwatch.Frequency / s_Frames;
        string t = ", a frame: steps " + (s_Sum[0] * ms).ToString("0.0") + " ms (" + ((double)s_Steps / s_Frames).ToString("0.00") + "), scripts " + (s_Sum[1] * ms).ToString("0.0")
                 + ", late " + (s_Sum[2] * ms).ToString("0.0") + ", drawing and waiting " + (s_Sum[3] * ms).ToString("0.0");
        Array.Clear(s_Sum, 0, 4); s_Steps = s_Frames = 0;
        return t;
    }
}
