// OriPort platform layer. GPL-3.0-or-later.
// On OpenGL ES a shader is compiled for the phone's GPU the first time something is drawn with it, which stalls the game on entering a new area or
// cutscene. The game has some 3500 shaders (and keyword variants of about 900). This compiles them all once, before the game starts, with a progress
// line; Unity keeps compiled programs on disk (UnityShaderCache), so later starts and later areas reuse them. Done again when the GPU driver or the
// installed game changes. Shaders that live inside scene bundles can't be loaded on their own and are left out.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public static class OriPortShaderWarmup
{
    const string Version = "1";

    /// <summary>0..1 while it runs.</summary>
    public static float Progress { get; private set; }
    public static bool Running { get; private set; }

    static string Marker => Path.Combine(Application.persistentDataPath, "shaders-ready.txt");

    static string Stamp(string dir)
    {
        string installed = Path.Combine(dir, "installed.txt");
        return Version + "|" + SystemInfo.graphicsDeviceName + "|" + SystemInfo.graphicsDeviceVersion + "|" + (File.Exists(installed) ? File.GetLastWriteTimeUtc(installed).Ticks.ToString() : "");
    }

    public static bool Needed(string dir)
    {
        if (!Application.isMobilePlatform) return false;
        try { return !File.Exists(Marker) || File.ReadAllText(Marker).Trim() != Stamp(dir); } catch (System.Exception) { return true; }
    }

    public static IEnumerator Run(string dir)
    {
        Running = true; Progress = 0f;
        float start = Time.realtimeSinceStartup;
        var files = Directory.GetFiles(Path.Combine(dir, "shared"), "*.bundle");
        System.Array.Sort(files, System.StringComparer.Ordinal);
        var seen = new HashSet<string>();
        int shaders = 0, variants = 0;
        for (int f = 0; f < files.Length; f++)
        {
            Progress = (float)f / files.Length;
            bool opened;
            var bundle = OriPortScenes.OpenShared(files[f], out opened);
            if (bundle == null || bundle.isStreamedSceneAssetBundle) continue;
            Shader[] found;
            try { found = bundle.LoadAllAssets<Shader>(); } catch (System.Exception) { found = new Shader[0]; }
            var set = new ShaderVariantCollection();
            foreach (var s in found)
            {
                if (s == null || !seen.Add(s.name)) continue;
                shaders++;
                variants += Add(set, s, new string[0]);
                string[] words;
                try { words = s.keywordSpace.keywordNames; } catch (System.Exception) { words = new string[0]; }
                foreach (var w in words) variants += Add(set, s, new[] { w });
            }
            // A slice a frame, so the progress line moves.
            while (set.variantCount > 0)
            {
                float t = Time.realtimeSinceStartup;
                bool done = false;
                while (!done && Time.realtimeSinceStartup - t < 0.05f) done = set.WarmUpProgressively(4);
                yield return null;
                if (done) break;
                if (Skipped(start)) break;
            }
            Object.Destroy(set);
            if (opened) bundle.Unload(true);
            if (Skipped(start)) { Running = false; Debug.Log("[OriPort] shader warm-up stopped after " + (Time.realtimeSinceStartup - start).ToString("0") + " s (" + shaders + " shaders), again next start"); yield break; }
        }
        Resources.UnloadUnusedAssets();
        Progress = 1f; Running = false;
        try { File.WriteAllText(Marker, Stamp(dir)); } catch (System.Exception) { }
        Debug.Log("[OriPort] shaders ready: " + shaders + " shaders, " + variants + " variants in " + (Time.realtimeSinceStartup - start).ToString("0") + " s" + CacheSize());
    }

    // A tap after the first seconds skips it for this start; after 8 minutes it gives up (a phone where it never ends must still get to the game).
    static bool Skipped(float start)
    {
        float t = Time.realtimeSinceStartup - start;
        return t > 480f || t > 3f && (Input.touchCount > 0 || Input.GetMouseButton(0));
    }

    static int Add(ShaderVariantCollection set, Shader s, string[] words)
    {
        try { set.Add(new ShaderVariantCollection.ShaderVariant(s, PassType.Normal, words)); return 1; }
        catch (System.Exception) { return 0; }
    }

    /// <summary>", shader cache N MB" if Unity's cache folder is found.</summary>
    public static string CacheSize()
    {
        try
        {
            foreach (var root in new[] { Application.temporaryCachePath, Application.persistentDataPath, Path.GetDirectoryName(Application.temporaryCachePath) })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                foreach (var d in Directory.GetDirectories(root, "UnityShaderCache", SearchOption.AllDirectories))
                {
                    long n = 0;
                    foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length;
                    return ", shader cache " + (n / 1048576f).ToString("0.0") + " MB (" + d + ")";
                }
            }
        }
        catch (System.Exception) { }
        return ", no shader cache folder found";
    }
}
