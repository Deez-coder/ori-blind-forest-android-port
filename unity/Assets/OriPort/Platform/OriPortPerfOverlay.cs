// OriPort platform layer. GPL-3.0-or-later.
// The performance overlay (launcher, graphics.ini "perf_overlay"): off, fps, or full.
//   fps:  frames a second and the slowest frame of the last half second;
//   full: also a graph of the last 120 frames (lines at 60 and 30 fps), the 1% low, what the game's own code takes,
//         resolution, memory, processor use and the phone's temperature (Android: OriGameActivity.stats).
// Text is rebuilt twice a second, the graph every frame; no Unity layout pass.
using System;
using System.Text;
using UnityEngine;

public sealed class OriPortPerfOverlay : MonoBehaviour
{
    /// <summary>"used MB|free MB|temperature|heat word|CPU percent", or null. Set by OriPortAndroid; asked every two seconds.</summary>
    public static Func<string> PhoneStats;

    const int Width = 120, Height = 40;
    const float Tallest = 50f;                    // milliseconds at the top of the graph
    static readonly Color32 Clear = new Color32(0, 0, 0, 150), Line = new Color32(255, 255, 255, 70);

    bool m_Full;
    float m_Accum, m_Worst, m_NextStats;
    int m_Frames, m_At, m_Seen;
    readonly float[] m_Ms = new float[Width], m_Sorted = new float[Width];
    readonly FrameTiming[] m_Timing = new FrameTiming[1];
    readonly StringBuilder m_Build = new StringBuilder(256);
    string m_Text = "", m_Phone = "";
    Texture2D m_Graph, m_Back;
    Color32[] m_Pixels;
    GUIStyle m_Style;

    public static void Create(bool full)
    {
        var go = new GameObject("OriPort performance overlay") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortPerfOverlay>().m_Full = full;
    }

    void Awake()
    {
        useGUILayout = false;
        m_Pixels = new Color32[Width * Height];
        m_Graph = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
        m_Back = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        m_Back.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f)); m_Back.Apply();
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime, ms = dt * 1000f;
        m_Accum += dt; m_Frames++;
        if (ms > m_Worst) m_Worst = ms;
        m_Ms[m_At] = ms; m_At = (m_At + 1) % Width;
        if (m_Seen < Width) m_Seen++;
        if (m_Full)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (Time.unscaledTime >= m_NextStats) { m_NextStats = Time.unscaledTime + 2f; ReadPhone(); }
        }
        if (m_Accum < 0.5f) return;

        m_Build.Length = 0;
        m_Build.Append(Mathf.RoundToInt(m_Frames / m_Accum)).Append(" fps   ").Append(m_Worst.ToString("0.0")).Append(" ms slowest");
        if (m_Full)
        {
            Array.Copy(m_Ms, m_Sorted, Width);
            Array.Sort(m_Sorted, 0, m_Seen);
            float low = m_Sorted[Mathf.Max(0, m_Seen - 1 - m_Seen / 100)];
            m_Build.Append("\n1% low ").Append(low > 0f ? Mathf.RoundToInt(1000f / low) : 0).Append(" fps");
            // Not gpuFrameTime: on an Adreno 750 (OpenGL ES) it said 23 ms during a steady 60 fps.
            if (FrameTimingManager.GetLatestTimings(1, m_Timing) > 0 && m_Timing[0].cpuMainThreadFrameTime > 0.0)
                m_Build.Append("   game code ").Append(m_Timing[0].cpuMainThreadFrameTime.ToString("0.0")).Append(" ms");
            m_Build.Append('\n').Append(Screen.width).Append(" x ").Append(Screen.height).Append(m_Phone);
        }
        m_Text = m_Build.ToString();
        m_Accum = 0f; m_Frames = 0; m_Worst = 0f;
    }

    void ReadPhone()
    {
        string s = null;
        try { if (PhoneStats != null) s = PhoneStats(); } catch (Exception) { }
        var w = s == null ? null : s.Split('|');
        m_Phone = w == null || w.Length < 5 ? "" : "   CPU use " + w[4] + "%\nMemory " + w[0] + " MB (free " + w[1] + ")   " + w[2] + " C" + (w[3] == "" ? "" : ", " + w[3]);
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        float unit = Screen.height / 100f;
        if (m_Style == null) { m_Style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) }; m_Style.normal.textColor = new Color(1f, 1f, 1f, 0.92f); }
        m_Style.fontSize = Mathf.Max(12, Mathf.RoundToInt(unit * 2.4f));
        float x = Mathf.Max(Screen.safeArea.xMin, 0f) + unit * 21f, y = unit * 1.5f, w = unit * (m_Full ? 52f : 34f), h = unit * (m_Full ? 25f : 4.2f);
        GUI.DrawTexture(new Rect(x - unit, y - unit * 0.6f, w, h), m_Back);
        GUI.Label(new Rect(x, y, w, h), m_Text, m_Style);
        if (!m_Full) return;
        for (int i = 0; i < Width; i++)
        {
            float ms = m_Ms[(m_At + i) % Width];
            int top = Mathf.Clamp(Mathf.RoundToInt(ms / Tallest * Height), 0, Height);
            Color32 bar = ms < 18.5f ? new Color32(80, 220, 120, 230) : ms < 34f ? new Color32(245, 190, 60, 230) : new Color32(235, 70, 60, 230);
            for (int r = 0; r < Height; r++) m_Pixels[r * Width + i] = r < top ? bar : r == (int)(16.7f / Tallest * Height) || r == (int)(33.3f / Tallest * Height) ? Line : Clear;
        }
        m_Graph.SetPixels32(m_Pixels);
        m_Graph.Apply(false);
        GUI.DrawTexture(new Rect(x, y + unit * 14.5f, w - unit * 2f, unit * 8.5f), m_Graph);
    }
}
