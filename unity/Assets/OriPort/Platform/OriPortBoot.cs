// OriPort platform layer. GPL-3.0-or-later.
// Start-up settings for phones, applied before the first scene loads:
//   - 60 fps target. Unity on Android defaults to 30 fps, and Ori advances its world by at most 1/60 s per frame
//     (Time.maximumDeltaTime), so at 30 fps the whole game would run at half speed;
//   - the launcher's graphics.ini: resolution scale, FPS counter (quality presets come with the mobile shaders);
//   - device facts in the log, for the launcher's Export logs.
using UnityEngine;

public static class OriPortBoot
{
    public static OriPortSettings Graphics { get; private set; }
    public static float ResolutionScale { get; private set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        Graphics = OriPortSettings.Load("graphics.ini");

        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;          // mobile ignores vSyncCount; targetFrameRate paces frames there

        if (Application.isMobilePlatform)
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            ResolutionScale = Mathf.Clamp(Graphics.GetFloat("resolution_scale", 1f), 0.5f, 1f);
            if (ResolutionScale < 0.999f)
            {
                var native = Screen.currentResolution;
                int w = Mathf.RoundToInt(native.width * ResolutionScale), h = Mathf.RoundToInt(native.height * ResolutionScale);
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            }
        }

        if (Graphics.GetOn("fps_counter", false)) OriPortFpsCounter.Create();

        Debug.Log($"[OriPort] boot: {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}, GPU {SystemInfo.graphicsDeviceName} " +
                  $"({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB), CPU {SystemInfo.processorType} x" +
                  $"{SystemInfo.processorCount}, RAM {SystemInfo.systemMemorySize} MB, screen {Screen.currentResolution.width}x" +
                  $"{Screen.currentResolution.height}, resolution scale {ResolutionScale:0.00}, target 60 fps");
    }
}

/// <summary>A small frame-rate readout: fps and the slowest frame of the last half second. No per-frame garbage.</summary>
public sealed class OriPortFpsCounter : MonoBehaviour
{
    float m_Accum, m_Worst;
    int m_Frames;
    string m_Text = "";
    GUIStyle m_Style;

    public static void Create()
    {
        var go = new GameObject("OriPort FPS");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<OriPortFpsCounter>();
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        m_Accum += dt;
        m_Frames++;
        if (dt > m_Worst) m_Worst = dt;
        if (m_Accum >= 0.5f)
        {
            m_Text = $"{m_Frames / m_Accum:0} fps  {m_Worst * 1000f:0.0} ms";
            m_Accum = 0f; m_Frames = 0; m_Worst = 0f;
        }
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (m_Style == null)
        {
            m_Style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40), fontStyle = FontStyle.Bold };
            m_Style.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }
        GUI.Label(new Rect(10, 6, 400, 60), m_Text, m_Style);
    }
}
