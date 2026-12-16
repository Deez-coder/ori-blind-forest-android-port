// OriPort platform layer. GPL-3.0-or-later.
// Start-up settings for phones, applied before the first scene loads:
//   - 60 fps target. Unity on Android defaults to 30 fps, and Ori advances its world by at most 1/60 s per frame
//     (Time.maximumDeltaTime), so at 30 fps the whole game would run at half speed unless told otherwise (OriPortFrameRate.Setup);
//   - the launcher's graphics.ini: resolution scale, performance overlay;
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
            ResolutionScale = Mathf.Clamp(Graphics.GetFloat("resolution_scale", 1f), 0.4f, 1f);
            if (ResolutionScale < 0.999f)
            {
                var size = OriPortScreen.Wanted = OriPortScreen.Size(ResolutionScale);
                Screen.SetResolution(size.x, size.y, FullScreenMode.FullScreenWindow);
            }
        }

        // For measuring: fewer helper threads wake the processor's cores less often. 0 leaves Unity's choice.
        int workers = Mathf.RoundToInt(Graphics.GetFloat("job_workers", 0f)), made = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
        if (workers > 0 && workers < made) Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = workers;
        Debug.Log("[OriPort] helper threads: " + Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount + " of " + made);

        string particles = Graphics.Get("particles", "full");
        OriPortParticles.Setup(particles);
        if (Application.isMobilePlatform) { OriPortFrameRate.Setup(Graphics.Get("frame_rate", "60"), Graphics.Get("below_60", "slow")); OriPortFrameRate.Create(); }
        OriPortPerfOverlay.Create();             // also when off: it can be turned on while the game runs

        Debug.Log($"[OriPort] boot: {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}, GPU {SystemInfo.graphicsDeviceName} " +
                  $"({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB), CPU {SystemInfo.processorType} x" +
                  $"{SystemInfo.processorCount}, RAM {SystemInfo.systemMemorySize} MB, screen {Screen.currentResolution.width}x" +
                  $"{Screen.currentResolution.height}, resolution scale {ResolutionScale:0.00}, particles {particles}, target 60 fps" +
                  (SystemInfo.SupportsTextureFormat(TextureFormat.DXT5) ? "" : ", no DXT: textures are unpacked, far more memory"));
        Application.lowMemory += () => Debug.LogWarning("[OriPort] Android says memory is low" + Memory());
    }

    /// <summary>", memory X MB, Y free" for the log (a crash report without it can't tell running out of memory from a bug); "" if unknown.</summary>
    public static string Memory()
    {
        try
        {
            string stats = OriPortPerfOverlay.PhoneStats == null ? null : OriPortPerfOverlay.PhoneStats();
            var w = stats == null ? new string[0] : stats.Split('|');
            return w.Length < 2 ? "" : ", memory " + w[0] + " MB, " + w[1] + " free";
        }
        catch (System.Exception) { return ""; }
    }
}
