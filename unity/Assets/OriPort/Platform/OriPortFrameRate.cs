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

    float m_Next, m_Time, m_Worst;
    int m_Frames, m_Slow;

    public static void Create()
    {
        var go = new GameObject("OriPort frame rate") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortFrameRate>();
    }

    /// <summary>The lowest rate the screen can show that is not below 60.</summary>
    public static int Target(float hz)
    {
        if (hz < 59f) return 60;
        return Mathf.Max(60, Mathf.CeilToInt(hz / Mathf.Floor(hz / 59f) - 0.1f));
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt < 1f)        // not the time the game was away
        {
            m_Time += dt; m_Frames++;
            if (dt > m_Worst) m_Worst = dt;
            if (dt > 0.02f) m_Slow++;
        }
        if (Time.unscaledTime < m_Next) return;
        m_Next = Time.unscaledTime + 1f;

        float hz = ScreenRate == null ? 0f : ScreenRate();
        int target = Target(hz);
        if (Application.targetFrameRate != target) Application.targetFrameRate = target;     // the game sets 60 itself, too
        if (Mathf.Abs(hz - Hz) > 1f) { Hz = hz; Debug.Log("[OriPort] screen " + hz.ToString("0.#") + " Hz, target " + target + " fps"); }

        if (m_Time < 30f) return;
        string phone = null;
        try { phone = OriPortPerfOverlay.PhoneStats == null ? null : OriPortPerfOverlay.PhoneStats(); } catch (Exception) { }
        var w = phone == null ? new string[0] : phone.Split('|');
        Debug.Log("[OriPort] speed: " + (m_Frames / m_Time).ToString("0.0") + " fps, " + m_Slow + " slow frames, slowest " + (m_Worst * 1000f).ToString("0") + " ms"
                  + (w.Length < 5 ? "" : ", " + w[2] + " C" + (w[3] == "" ? "" : " " + w[3])));
        m_Time = m_Worst = 0f; m_Frames = m_Slow = 0;
    }
}
