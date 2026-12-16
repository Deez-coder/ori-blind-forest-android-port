// OriPort platform layer. GPL-3.0-or-later.
// The performance overlay (launcher, graphics.ini):
//   perf_overlay = off | on          ("fps" and "full" are what versions before 0.1.7 wrote; both mean on)
//   perf_<stat>  = on | off          one per stat, see Stats
//   perf_pos     = x y size          x, y: 0 = against the left/top edge, 1 = against the right/bottom; size 1 = as made
// The file is looked at once a second, so changes made in the launcher or the layout editor (PerfOverlay.java, which draws the same
// box) show while the game runs. Text is rebuilt twice a second, the graph every frame; no Unity layout pass.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

public sealed class OriPortPerfOverlay : MonoBehaviour
{
    /// <summary>"used MB|free MB|battery temperature|heat word|CPU percent of all cores|watts or "charging"", or null. Set by OriPortAndroid;
    /// asked every two seconds.</summary>
    public static Func<string> PhoneStats;

    // The order of PerfOverlay.java's KEYS.
    enum Stat { Fps, Slowest, Low, Code, Res, Hz, Cpu, Memory, Temp, Graph, Count }
    static readonly string[] Keys = { "fps", "slowest", "low", "code", "res", "hz", "cpu", "memory", "temp", "graph" };

    const int Width = 120, Height = 40;
    const float Tallest = 50f;                    // milliseconds at the top of the graph
    static readonly Color32 Clear = new Color32(0, 0, 0, 150), Line = new Color32(255, 255, 255, 70);

    bool m_On, m_Placed;
    float m_X, m_Y, m_Size = 1f;
    readonly bool[] m_Show = new bool[(int)Stat.Count];
    DateTime m_FileTime;
    float m_NextLook;

    float m_Accum, m_Worst, m_NextStats;
    int m_Frames, m_At, m_Seen;
    readonly float[] m_Ms = new float[Width];
    // "1% low": the average of the slowest 1 in 100 of the last 1000 frames (about 17 s).
    readonly float[] m_Long = new float[1000], m_Sorted = new float[1000];
    int m_LongAt;
    double m_Code;
    int m_CodeFrames;
    readonly FrameTiming[] m_Timing = new FrameTiming[1];
    readonly StringBuilder m_Build = new StringBuilder(128);
    readonly List<string> m_Rows = new List<string>();
    string[] m_Phone;
    float m_TextWidth;                            // the widest so far, so the box does not twitch with the digits
    int m_MeasuredFont;
    bool m_Measure;
    Texture2D m_Graph, m_Back;
    Color32[] m_Pixels;
    GUIStyle m_Style;
    readonly GUIContent m_Content = new GUIContent();

    public static void Create()
    {
        var go = new GameObject("OriPort performance overlay") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<OriPortPerfOverlay>();
    }

    void Awake()
    {
        useGUILayout = false;
        m_Pixels = new Color32[Width * Height];
        m_Graph = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
        m_Back = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        m_Back.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f)); m_Back.Apply();
    }

    bool Has(Stat s) { return m_Show[(int)s]; }

    void ReadSettings()
    {
        if (OriPortPaths.ConfigDir == null) return;
        try
        {
            DateTime t = File.GetLastWriteTimeUtc(Path.Combine(OriPortPaths.ConfigDir, "graphics.ini"));
            if (t == m_FileTime) return;
            var ini = OriPortSettings.Load("graphics.ini");
            m_FileTime = t;

            string mode = ini.Get("perf_overlay", "off").ToLowerInvariant();
            m_On = mode == "on" || mode == "fps" || mode == "full";
            for (int i = 0; i < Keys.Length; i++) m_Show[i] = ini.GetOn("perf_" + Keys[i], mode == "full" || i <= (int)Stat.Slowest);

            var p = ini.Get("perf_pos", "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            m_Placed = p.Length >= 2 && Number(p[0], out m_X) && Number(p[1], out m_Y);
            if (p.Length < 3 || !Number(p[2], out m_Size)) m_Size = 1f;
            m_Size = Mathf.Clamp(m_Size, 0.5f, 2.5f);
            m_X = Mathf.Clamp01(m_X); m_Y = Mathf.Clamp01(m_Y);

            m_TextWidth = 0f; m_Accum = 0f; m_Frames = 0; m_Worst = 0f; m_NextStats = 0f;
        }
        catch (Exception) { }                     // being written just now: again in a second
    }

    static bool Number(string s, out float f) { return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f); }

    void Update()
    {
        if (Time.unscaledTime >= m_NextLook) { m_NextLook = Time.unscaledTime + 1f; ReadSettings(); }
        if (!m_On) return;

        float dt = Time.unscaledDeltaTime, ms = dt * 1000f;
        if (dt > 1f) return;                      // the time away from the game, not a frame
        m_Accum += dt; m_Frames++;
        if (ms > m_Worst) m_Worst = ms;
        m_Ms[m_At] = ms; m_At = (m_At + 1) % Width;
        m_Long[m_LongAt] = ms; m_LongAt = (m_LongAt + 1) % m_Long.Length;
        if (m_Seen < m_Long.Length) m_Seen++;
        if (Has(Stat.Code))
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, m_Timing) > 0 && m_Timing[0].cpuMainThreadFrameTime > 0.0) { m_Code += m_Timing[0].cpuMainThreadFrameTime; m_CodeFrames++; }
        }
        if ((Has(Stat.Cpu) || Has(Stat.Memory) || Has(Stat.Temp)) && Time.unscaledTime >= m_NextStats) { m_NextStats = Time.unscaledTime + 2f; ReadPhone(); }
        if (m_Accum < 0.5f) return;
        BuildText();
        m_Accum = 0f; m_Frames = 0; m_Worst = 0f; m_Code = 0.0; m_CodeFrames = 0;
    }

    void BuildText()
    {
        m_Rows.Clear();

        if (Has(Stat.Fps)) Part(Mathf.RoundToInt(m_Frames / m_Accum) + " fps");
        if (Has(Stat.Slowest)) Part(m_Worst.ToString("0.0") + " ms slowest");
        EndRow();

        if (Has(Stat.Low))
        {
            Array.Copy(m_Long, m_Sorted, m_Long.Length);
            Array.Sort(m_Sorted, 0, m_Seen);
            int worst = Mathf.Max(1, m_Seen / 100);
            float low = 0f;
            for (int i = 0; i < worst; i++) low += m_Sorted[m_Seen - 1 - i] / worst;
            Part("1% low " + (low > 0f ? Mathf.RoundToInt(1000f / low) : 0) + " fps");
        }
        // Not gpuFrameTime: on an Adreno 750 (OpenGL ES) it said 23 ms during a steady 60 fps.
        if (Has(Stat.Code) && m_CodeFrames > 0) Part("game code " + (m_Code / m_CodeFrames).ToString("0.0") + " ms");
        EndRow();

        if (Has(Stat.Res)) Part(Screen.width + " x " + Screen.height);
        if (Has(Stat.Hz) && OriPortFrameRate.Hz > 0f) Part("screen " + OriPortFrameRate.Hz.ToString("0") + " Hz");
        if (Has(Stat.Cpu) && m_Phone != null) Part("CPU use " + m_Phone[4] + "%");
        EndRow();

        if (Has(Stat.Memory) && m_Phone != null) Part("Memory " + m_Phone[0] + " MB (free " + m_Phone[1] + ")");
        if (Has(Stat.Temp) && m_Phone != null) Part("battery " + m_Phone[2] + " C" + (m_Phone[3] == "" ? "" : ", " + m_Phone[3]));
        EndRow();
        m_Measure = true;
    }

    void Part(string s) { if (m_Build.Length > 0) m_Build.Append("   "); m_Build.Append(s); }
    void EndRow() { if (m_Build.Length > 0) m_Rows.Add(m_Build.ToString()); m_Build.Length = 0; }

    void ReadPhone()
    {
        string s = null;
        try { if (PhoneStats != null) s = PhoneStats(); } catch (Exception) { }
        var w = s == null ? null : s.Split('|');
        m_Phone = w == null || w.Length < 5 ? null : w;
    }

    void OnGUI()
    {
        if (!m_On || Event.current.type != EventType.Repaint) return;
        bool graph = Has(Stat.Graph);
        if (m_Rows.Count == 0 && !graph) return;

        float unit = Screen.height / 100f, u = unit * m_Size;
        if (m_Style == null) { m_Style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) }; m_Style.normal.textColor = new Color(1f, 1f, 1f, 0.92f); }
        int font = Mathf.Max(8, Mathf.RoundToInt(u * 2.4f));
        m_Style.fontSize = font;
        if (font != m_MeasuredFont) { m_MeasuredFont = font; m_TextWidth = 0f; m_Measure = true; }
        if (m_Measure)
        {
            m_Measure = false;
            for (int i = 0; i < m_Rows.Count; i++) { m_Content.text = m_Rows[i]; m_TextWidth = Mathf.Max(m_TextWidth, m_Style.CalcSize(m_Content).x); }
        }

        // The same sums as PerfOverlay.java.
        float row = font * 1.25f, padX = u, padY = u * 0.6f, gap = graph && m_Rows.Count > 0 ? u * 0.8f : 0f, graphH = graph ? u * 8.5f : 0f;
        float inner = graph ? Mathf.Max(m_TextWidth, u * 30f) : m_TextWidth;
        float w = inner + padX * 2f, h = m_Rows.Count * row + gap + graphH + padY * 2f;
        float x = m_Placed ? m_X * (Screen.width - w) : Mathf.Max(Screen.safeArea.xMin, 0f) + unit * 20f;
        float y = m_Placed ? m_Y * (Screen.height - h) : unit * 0.9f;

        GUI.DrawTexture(new Rect(x, y, w, h), m_Back);
        for (int i = 0; i < m_Rows.Count; i++) GUI.Label(new Rect(x + padX, y + padY + i * row, inner + u, row * 1.2f), m_Rows[i], m_Style);
        if (!graph) return;
        for (int i = 0; i < Width; i++)
        {
            float ms = m_Ms[(m_At + i) % Width];
            int top = Mathf.Clamp(Mathf.RoundToInt(ms / Tallest * Height), 0, Height);
            Color32 bar = ms < 18.5f ? new Color32(80, 220, 120, 230) : ms < 34f ? new Color32(245, 190, 60, 230) : new Color32(235, 70, 60, 230);
            for (int r = 0; r < Height; r++) m_Pixels[r * Width + i] = r < top ? bar : r == (int)(16.7f / Tallest * Height) || r == (int)(33.3f / Tallest * Height) ? Line : Clear;
        }
        m_Graph.SetPixels32(m_Pixels);
        m_Graph.Apply(false);
        GUI.DrawTexture(new Rect(x + padX, y + padY + m_Rows.Count * row + gap, inner, graphH), m_Graph);
    }
}
