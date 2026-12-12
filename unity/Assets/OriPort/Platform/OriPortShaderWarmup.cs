// OriPort platform layer. GPL-3.0-or-later.
// On OpenGL ES a shader is compiled for the phone's GPU the first time something is drawn with it, which stalls the game on entering a new area or
// cutscene. The game has some 3,800 shaders in 303 shared bundles (about 900 with keyword variants). The bundles list only one asset each, which
// pulls in everything the bundle holds, so this loads each whole bundle once (in the background), compiles its shaders and unloads it again,
// with a progress line. Unity keeps compiled programs on disk (UnityShaderCache), so later starts and areas reuse them. Done again when the GPU
// driver or the installed game changes; a skipped run carries on next start from the bundle it reached. Shaders inside scene bundles are left out.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public static class OriPortShaderWarmup
{
    const string Version = "2";

    /// <summary>0..1 while it runs.</summary>
    public static float Progress { get; private set; }
    public static bool Running { get; private set; }

    static string Marker => Path.Combine(Application.persistentDataPath, "shaders-ready.txt");

    static string Stamp(string dir)
    {
        string installed = Path.Combine(dir, "installed.txt");
        return Version + "|" + SystemInfo.graphicsDeviceName + "|" + SystemInfo.graphicsDeviceVersion + "|" + (File.Exists(installed) ? File.GetLastWriteTimeUtc(installed).Ticks.ToString() : "");
    }

    // The marker: the stamp, then "done" or the first bundle not yet warmed.
    static string[] ReadMarker() { try { return File.Exists(Marker) ? File.ReadAllLines(Marker) : new string[0]; } catch (System.Exception) { return new string[0]; } }
    static void WriteMarker(string dir, string state) { try { File.WriteAllText(Marker, Stamp(dir) + "\n" + state + "\n"); } catch (System.Exception) { } }

    public static bool Needed(string dir)
    {
        if (!Application.isMobilePlatform) return false;
        var m = ReadMarker();
        return !(m.Length >= 2 && m[0].Trim() == Stamp(dir) && m[1].Trim() == "done");
    }

    public static IEnumerator Run(string dir)
    {
        Running = true; Progress = 0f;
        float start = Time.realtimeSinceStartup, loading = 0f;
        var files = Directory.GetFiles(Path.Combine(dir, "shared"), "*.bundle");
        System.Array.Sort(files, System.StringComparer.Ordinal);
        var m = ReadMarker();
        int first = 0;
        if (m.Length >= 2 && m[0].Trim() == Stamp(dir)) int.TryParse(m[1].Trim(), out first);
        var seen = new HashSet<Shader>(Resources.FindObjectsOfTypeAll<Shader>());   // already in memory: in use, compiled when drawn
        int shaders = 0, variants = 0;
        for (int f = first; f < files.Length; f++)
        {
            Progress = (float)f / files.Length;
            bool opened;
            var bundle = OriPortScenes.OpenShared(files[f], out opened);
            if (bundle == null || bundle.isStreamedSceneAssetBundle) continue;
            // An open bundle (the resources ones) is in use: loading all of it would keep it all in memory.
            if (!opened) continue;
            float t0 = Time.realtimeSinceStartup;
            var load = bundle.LoadAllAssetsAsync();
            while (!load.isDone) yield return null;
            loading += Time.realtimeSinceStartup - t0;
            var set = new ShaderVariantCollection();
            foreach (var s in Resources.FindObjectsOfTypeAll<Shader>())
            {
                if (s == null || !seen.Add(s)) continue;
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
            }
            Object.Destroy(set);
            bundle.Unload(true);
            seen.RemoveWhere(x => x == null);
            if (f % 20 == 19) WriteMarker(dir, (f + 1).ToString());
            if (Skipped(start))
            {
                WriteMarker(dir, (f + 1).ToString());
                Running = false;
                Debug.Log("[OriPort] shader warm-up stopped at bundle " + (f + 1) + " of " + files.Length + " after " + (Time.realtimeSinceStartup - start).ToString("0") + " s (" + shaders + " shaders), carries on next start");
                yield break;
            }
        }
        Resources.UnloadUnusedAssets();
        Progress = 1f; Running = false;
        WriteMarker(dir, "done");
        Debug.Log("[OriPort] shaders ready: " + shaders + " shaders, " + variants + " variants in " + (Time.realtimeSinceStartup - start).ToString("0") + " s (loading " + loading.ToString("0") + " s)" + (first > 0 ? ", from bundle " + first : "") + CacheSize());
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
