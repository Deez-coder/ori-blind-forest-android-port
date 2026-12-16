// OriPort platform layer. GPL-3.0-or-later.
// The frame rate on screens that are not 60 or 120 Hz. Unity can only show frames at the screen's rate divided by a whole number, and
// rounds a target of 60 down: 48 fps at 144 Hz, 45 at 90 Hz. Below 60 the game runs in slow motion. OriGameActivity asks Android for a
// 60 Hz screen; where that is refused (or the screen changes its rate as it likes), the target is the lowest such rate from 60 up.
// Also writes the frame rate to the log twice a minute, so a tester's log shows it.
using System;
using UnityEngine;

public sealed class OriPortFrameRate : MonoBehaviour
{
    /// <summary>The screen's rate in Hz, 0 if unknown. Set by OriPortAndroid.</summary>
    public static Func<float> ScreenRate;

    public static float Hz { get; private set; }

    /// <summary>Tells Android how long the game worked on the last frame (microseconds) and the rate it aims at. Set by OriPortAndroid.</summary>
    public static Action<int, int> Worked;

    // graphics.ini "frame_rate" = 60 | 30 and "below_60" = slow | skip. The game's world moves 1/60 s per step, and as made Unity takes at most one
    // step per drawn frame (maximumDeltaTime = 1/60): under 60 fps everything slows down. Allowing two steps per frame keeps the speed, at
    // 30 fps (two steps in every frame) and in "skip" (a second step whenever a frame was late). The extra 10% lets an uneven frame catch up.
    const float TwoSteps = 2.2f / 60f;
    static int s_Want = 60;
    static float s_SlowFrame = 0.02f, s_LongFrame = 0.025f;

    public static void Setup(string rate, string below)
    {
        s_Want = rate == "30" ? 30 : 60;
        if (s_Want == 30) { s_SlowFrame = 0.037f; s_LongFrame = 0.045f; }
        if (s_Want == 30 || below == "skip") Time.maximumDeltaTime = TwoSteps;
        Application.targetFrameRate = s_Want;
        Debug.Log("[OriPort] frame rate " + s_Want + (s_Want == 30 ? " at full speed" : below == "skip" ? ", skips frames below that" : ", slows down below that") + ", step "
                  + Time.fixedDeltaTime.ToString("0.0000") + ", at most " + Time.maximumDeltaTime.ToString("0.0000") + " s a frame");
    }

    float m_Next, m_Time, m_Worst;
    int m_Frames, m_Slow;
    // Where the time goes (FrameTimingManager): the game's code and Unity's work on the main thread, and the thread that sends the drawing to the GPU.
    readonly FrameTiming[] m_Timing = new FrameTiming[1];
    double m_Main, m_Render, m_MainWorst, m_SlowMain;
    int m_Timed, m_SlowTimed, m_Gc = -1, m_Stalls, m_StallsNow, m_GcFrame = -1;

    // The last frames (end time, length, memory cleanup in it), so a death can show what came just before it, and what came in the 10 s after.
    const int Kept = 512;
    readonly float[] m_At = new float[Kept], m_Len = new float[Kept];
    readonly bool[] m_GcAt = new bool[Kept];
    int m_Next_;
    float m_DeathSeen = -1f, m_DeathAt = -1f;
    readonly System.Text.StringBuilder m_After = new System.Text.StringBuilder();
    int m_AfterCount, m_Deaths;

    static string Frame(float rel, float len, bool gc) { return " " + (rel >= 0f ? "+" : "") + rel.ToString("0.00") + "s " + (len * 1000f).ToString("0") + (gc ? "ms*" : "ms"); }

    // Frames over 25 ms around a death, two lines per death (at most 40 deaths). "*": a memory cleanup ended in that frame.
    void AroundDeath(float now, float dt, bool gc)
    {
        if (OriPortMark.What == "Ori died" && OriPortMark.When != m_DeathSeen)
        {
            m_DeathSeen = OriPortMark.When;
            if (m_DeathAt >= 0f) EndAfter();
            m_DeathAt = OriPortMark.When;
            if (m_Deaths++ < 40)
            {
                var b = new System.Text.StringBuilder("[OriPort] frames over " + (s_LongFrame * 1000f).ToString("0") + " ms in the 4 s before Ori died:");
                int n = 0;
                for (int i = 1; i <= Kept; i++)
                {
                    int k = (m_Next_ - i + Kept) % Kept;
                    if (m_At[k] <= 0f || m_At[k] < m_DeathAt - 4f) break;
                    if (m_Len[k] > s_LongFrame) n++;
                }
                // Oldest first.
                for (int i = Kept; i >= 1; i--)
                {
                    int k = (m_Next_ - i + Kept) % Kept;
                    if (m_At[k] <= 0f || m_At[k] < m_DeathAt - 4f || m_Len[k] <= s_LongFrame) continue;
                    b.Append(Frame(m_At[k] - m_DeathAt, m_Len[k], m_GcAt[k]));
                }
                Debug.Log(n == 0 ? "[OriPort] no long frames in the 4 s before Ori died" : b.ToString());
            }
            m_After.Length = 0; m_AfterCount = 0;
        }
        m_At[m_Next_] = now; m_Len[m_Next_] = dt; m_GcAt[m_Next_] = gc; m_Next_ = (m_Next_ + 1) % Kept;
        if (m_DeathAt < 0f) return;
        if (now - m_DeathAt > 10f) { EndAfter(); return; }
        if (dt > s_LongFrame && m_AfterCount < 60) { m_After.Append(Frame(now - m_DeathAt, dt, gc)); m_AfterCount++; }
    }

    void EndAfter()
    {
        if (m_Deaths <= 40) Debug.Log(m_AfterCount == 0 ? "[OriPort] no long frames in the 10 s after Ori died" : "[OriPort] frames over " + (s_LongFrame * 1000f).ToString("0") + " ms in the 10 s after Ori died:" + m_After);
        m_DeathAt = -1f; m_After.Length = 0; m_AfterCount = 0;
    }

    public static void Create()
    {
        var go = new GameObject("OriPort frame rate") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortFrameRate>();
        OriPortPhases.Install();
        Debug.Log("[OriPort] memory cleanup: " + (UnityEngine.Scripting.GarbageCollector.isIncremental ? "incremental, " + (UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds / 1000000f).ToString("0.#") + " ms a frame" : "all at once") +
                  ", mode " + UnityEngine.Scripting.GarbageCollector.GCMode);
    }

    /// <summary>The lowest rate the screen can show that is not below the one wanted (60, or 30).</summary>
    public static int Target(float hz)
    {
        float least = s_Want - 1f;
        if (hz < least) return s_Want;
        return Mathf.Max(s_Want, Mathf.CeilToInt(hz / Mathf.Floor(hz / least) - 0.1f));
    }

    // "main thread 9.1 ms (slow frames 21.0, worst 40), render thread 3.2 ms, 2 memory cleanups": a slow frame with a short main thread was waiting for the GPU.
    string Where()
    {
        int gc = GC.CollectionCount(0), cleanups = m_Gc < 0 ? 0 : gc - m_Gc;
        m_Gc = gc;
        string s = m_Timed == 0 ? "" : ", main thread " + (m_Main / m_Timed).ToString("0.0") + " ms" + (m_SlowTimed == 0 ? "" : " (slow frames " + (m_SlowMain / m_SlowTimed).ToString("0.0") + ")")
            + ", worst " + m_MainWorst.ToString("0") + ", render thread " + (m_Render / m_Timed).ToString("0.0") + " ms";
        m_Main = m_Render = m_MainWorst = m_SlowMain = 0; m_Timed = m_SlowTimed = 0;
        return s + ", " + cleanups + " memory cleanups";
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        FrameTimingManager.CaptureFrameTimings();
        bool timed = FrameTimingManager.GetLatestTimings(1, m_Timing) > 0 && m_Timing[0].cpuMainThreadFrameTime > 0.0;
        int gcNow = GC.CollectionCount(0);
        bool gcHere = m_GcFrame >= 0 && gcNow != m_GcFrame;     // a memory cleanup ended since the last frame
        m_GcFrame = gcNow;
        if (dt < 1f && !OriPortShaderWarmup.Running) AroundDeath(Time.realtimeSinceStartup, dt, gcHere);
        if (dt < 1f)        // not the time the game was away
        {
            m_Time += dt; m_Frames++;
            if (dt > m_Worst) m_Worst = dt;
            if (dt > s_SlowFrame) m_Slow++;
            if (timed)
            {
                double main = m_Timing[0].cpuMainThreadFrameTime;
                if (Worked != null)
                {
                    double busy = Math.Max(main - m_Timing[0].cpuMainThreadPresentWaitTime, m_Timing[0].cpuRenderThreadFrameTime);
                    Worked((int)(Math.Max(0.1, Math.Min(busy, 200.0)) * 1000.0), Application.targetFrameRate);
                }
                m_Timed++; m_Main += main; m_Render += m_Timing[0].cpuRenderThreadFrameTime;
                if (main > m_MainWorst) m_MainWorst = main;
                if (dt > s_SlowFrame) { m_SlowTimed++; m_SlowMain += main; }
            }
            // A long frame: what was going on. Not during the shader warm-up (all its frames are long); at most 12 per 30 s, 300 in all.
            // Within 10 s of Ori dying or a checkpoint coming back, shorter ones too (over 40 ms).
            bool afterDeath = (OriPortMark.What == "Ori died" || OriPortMark.What == "checkpoint restored") && Time.realtimeSinceStartup - OriPortMark.When < 10f;
            if ((dt > 0.1f || afterDeath && dt > Mathf.Max(0.04f, s_LongFrame)) && !OriPortShaderWarmup.Running && m_StallsNow < 12 && m_Stalls < 300 && Time.realtimeSinceStartup > 20f)
            {
                m_Stalls++; m_StallsNow++;
                Debug.Log("[OriPort] stall " + (dt * 1000f).ToString("0") + " ms" + (timed ? ", main thread " + m_Timing[0].cpuMainThreadFrameTime.ToString("0") + " ms, render thread " +
                          m_Timing[0].cpuRenderThreadFrameTime.ToString("0") + " ms" : "") + OriPortMark.Since() + (gcHere ? ", a memory cleanup in this frame" : "") + ", " + gcNow + " cleanups so far");
            }
        }
        if (Time.unscaledTime < m_Next) return;
        m_Next = Time.unscaledTime + 1f;

        float hz = ScreenRate == null ? 0f : ScreenRate();
        int target = Target(hz);
        if (Application.targetFrameRate != target) Application.targetFrameRate = target;     // the game sets 60 itself, too
        OriPortScreen.Keep();
        if (Mathf.Abs(hz - Hz) > 1f) { Hz = hz; Debug.Log("[OriPort] screen " + hz.ToString("0.#") + " Hz, target " + target + " fps"); }

        if (m_Time < 30f) return;
        string phone = null;
        try { phone = OriPortPerfOverlay.PhoneStats == null ? null : OriPortPerfOverlay.PhoneStats(); } catch (Exception) { }
        var w = phone == null ? new string[0] : phone.Split('|');
        Debug.Log("[OriPort] speed: " + (m_Frames / m_Time).ToString("0.0") + " fps, " + m_Slow + " slow frames, slowest " + (m_Worst * 1000f).ToString("0") + " ms"
                  + (w.Length < 5 ? "" : ", " + w[2] + " C" + (w[3] == "" ? "" : " " + w[3]) + (w.Length < 6 || w[5] == "" ? "" : ", " + w[5])) + Where() + OriPortPhases.Text());
        m_Time = m_Worst = 0f; m_Frames = m_Slow = 0; m_StallsNow = 0;
    }
}
