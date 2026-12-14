// OriPort platform layer. GPL-3.0-or-later.
// The game's Resolution option on a phone. The game lists PC sizes and shapes; here it lists the screen's own size and
// parts of it, and the choice is kept (graphics.ini, resolution_scale: the launcher's setting too).
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public static class OriPortScreen
{
    static readonly int[] Percent = { 100, 90, 80, 70, 60, 50, 40 };

    public static bool Phone => Application.platform == RuntimePlatform.Android;
    static int NativeWidth => Mathf.Max(Display.main.systemWidth, Display.main.systemHeight);
    static int NativeHeight => Mathf.Min(Display.main.systemWidth, Display.main.systemHeight);

    public static Vector2Int Size(float scale) => new Vector2Int(Mathf.RoundToInt(NativeWidth * scale / 2f) * 2, Mathf.RoundToInt(NativeHeight * scale / 2f) * 2);

    /// <summary>In place of Screen.resolutions.</summary>
    public static Resolution[] Resolutions
    {
        get
        {
            if (!Phone) return Screen.resolutions;
            var r = new Resolution[Percent.Length];
            for (int i = 0; i < r.Length; i++) { var s = Size(Percent[i] / 100f); r[i] = new Resolution { width = s.x, height = s.y, refreshRate = 60 }; }
            return r;
        }
    }

    /// <summary>In place of ResolutionOptions.GetAspectRatio on a phone; "" keeps a size off the list.</summary>
    public static string Label(Vector2 size)
    {
        foreach (int p in Percent) { var s = Size(p / 100f); if (s.x == (int)size.x && s.y == (int)size.y) return "[" + p + "%]"; }
        return "";
    }

    /// <summary>The size last asked for on a phone; 0 for the screen's own.</summary>
    public static Vector2Int Wanted;

    /// <summary>Asks again if the picture's size is not the one asked for (it was set while the phone was upright).</summary>
    public static void Keep()
    {
        if (!Phone || Wanted.x == 0 || Screen.width == Wanted.x && Screen.height == Wanted.y) return;
        if (Screen.width < Screen.height) return;       // still turning
        Debug.Log("[OriPort] picture " + Screen.width + "x" + Screen.height + ", asked for " + Wanted.x + "x" + Wanted.y + " again");
        Screen.SetResolution(Wanted.x, Wanted.y, FullScreenMode.FullScreenWindow);
    }

    /// <summary>In place of Screen.SetResolution.</summary>
    public static void Set(int width, int height, bool fullScreen)
    {
        if (!Phone) { Screen.SetResolution(width, height, fullScreen); return; }
        Wanted = new Vector2Int(width, height);
        Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow);
        if (OriPortPaths.ConfigDir == null) return;
        string path = Path.Combine(OriPortPaths.ConfigDir, "graphics.ini"), line = "resolution_scale = " + ((float)height / NativeHeight).ToString("0.00", CultureInfo.InvariantCulture);
        var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
        int at = lines.FindIndex(l => l.TrimStart().StartsWith("resolution_scale", System.StringComparison.OrdinalIgnoreCase));
        if (at >= 0) lines[at] = line; else lines.Add(line);
        File.WriteAllLines(path, lines);
    }

    /// <summary>In place of Application.runInBackground's setter. The game switches it whenever focus changes; on a phone
    /// Android pauses and resumes the app itself, so it is left alone.</summary>
    public static void SetRunInBackground(bool on) { if (!Phone) Application.runInBackground = on; }

    /// <summary>In place of Screen.fullScreen's setter: a phone game stays full screen.</summary>
    public static void SetFullScreen(bool on) { if (!Phone) Screen.fullScreen = on; }
}
