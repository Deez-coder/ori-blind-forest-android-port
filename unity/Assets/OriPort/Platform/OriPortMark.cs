// OriPort platform layer. GPL-3.0-or-later.
// The last thing that happened (a scene asked for, Ori died, a checkpoint restored), so a slow frame in the log can say what it came after.
// The game glue sets it too, so this file is also in the glue's reference build (build-glue.sh).
using UnityEngine;

public static class OriPortMark
{
    public static string What { get; private set; }
    public static float When { get; private set; }

    public static void Set(string what) { What = what; When = Time.realtimeSinceStartup; }

    /// <summary>", 0.3 s after Ori died", or "".</summary>
    public static string Since() { return What == null ? "" : ", " + (Time.realtimeSinceStartup - When).ToString("0.0") + " s after " + What; }
}
