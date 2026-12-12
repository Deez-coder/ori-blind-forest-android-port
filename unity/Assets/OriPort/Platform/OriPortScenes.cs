// OriPort platform layer. GPL-3.0-or-later.
// The game's scene loads come here (redirected in its DLL by the converter's `ilpatch`). Each converted scene is a
// bundle of its own and needs some shared bundles; they are opened when the scene is first asked for, because every
// open bundle costs memory (all 605 together: about 300 MB).
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriPortScenes
{
    static string s_dir;
    static Dictionary<string, string[]> s_needs;             // scene -> shared bundles
    static readonly Dictionary<string, AssetBundle> s_open = new Dictionary<string, AssetBundle>();

    public static int OpenCount { get { return s_open.Count; } }

    /// <summary>Reads &lt;dir&gt;/shared/scene-deps.txt and opens the resources bundle; without it scenes load normally.</summary>
    public static bool Init(string dir)
    {
        string list = Path.Combine(dir, "shared/scene-deps.txt");
        if (!File.Exists(list)) return false;
        s_dir = dir;
        s_needs = new Dictionary<string, string[]>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadAllLines(list))
        {
            int c = line.IndexOf(':');
            if (c > 0) s_needs[line.Substring(0, c)] = line.Substring(c + 1).Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        }
        // Dependencies first: the resources bundle lists assets that live in them, and Unity drops those it can't find.
        foreach (var b in s_needs["@resources"]) Open("shared/" + b);
        OriPortResources.Bundle = Open("shared/resources.bundle");
        return OriPortResources.Bundle != null;
    }

    static AssetBundle Open(string path)
    {
        AssetBundle b;
        if (s_open.TryGetValue(path, out b)) return b;
        b = AssetBundle.LoadFromFile(Path.Combine(s_dir, path));
        if (b == null) Debug.LogError("[OriPort] could not open " + path);
        s_open[path] = b;
        return b;
    }

    static void Ensure(string scene)
    {
        // On the PC the game loads at High priority until its shader warm-up scene sets BelowNormal for the rest of the game
        // (UberShaderPrewarmer.Awake). That scene is skipped here, so the game kept High: Unity then spends up to 50 ms of every frame
        // bringing in a streamed area, which stutters while running or falling into one. introLogos comes right after the warm-up on the PC.
        if (scene == "introLogos" && Application.backgroundLoadingPriority == ThreadPriority.High)
        {
            Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
            Debug.Log("[OriPort] loading in the background at BelowNormal from now on, as on the PC");
        }
        string[] needs;
        if (s_needs == null || !s_needs.TryGetValue(scene, out needs)) return;
        string path = "scenes/" + scene + ".bundle";
        AssetBundle old;
        if (s_open.TryGetValue(path, out old))
        {
            // Loaded before. When the game unloads a scene it destroys the scene's own materials and meshes
            // (SceneRoot.SceneResources), and Unity can't load a destroyed asset again from a bundle that stays open:
            // the scene would come back pink. A freshly opened bundle has them all.
            if (old != null) old.Unload(false);
            s_open.Remove(path);
        }
        LastScene = scene; LastSceneTime = Time.realtimeSinceStartup; OriPortMark.Set("asking for " + scene);
        float t = Time.realtimeSinceStartup; int before = s_open.Count;
        foreach (var b in needs) Open("shared/" + b);
        Open(path);
        Debug.Log("[OriPort] scene " + scene + ": opened " + (s_open.Count - before) + " bundles (" + s_open.Count + " open) in " +
                  Mathf.RoundToInt((Time.realtimeSinceStartup - t) * 1000f) + " ms" + OriPortBoot.Memory());
    }

    /// <summary>The scene last asked for and when (Time.realtimeSinceStartup), for the log.</summary>
    public static string LastScene { get; private set; }
    public static float LastSceneTime { get; private set; }

    /// <summary>A shared bundle by its full path: the open one, or opened now (opened = true: the caller unloads it again).</summary>
    public static AssetBundle OpenShared(string file, out bool opened)
    {
        string path = "shared/" + Path.GetFileName(file);
        AssetBundle b;
        opened = false;
        if (s_open.TryGetValue(path, out b)) return b;
        opened = true;
        return AssetBundle.LoadFromFile(file);
    }

    // The shapes of UnityEngine.Application's old calls.
    public static bool CanStreamedLevelBeLoaded(string scene)
    {
        return s_needs != null ? s_needs.ContainsKey(scene) : Application.CanStreamedLevelBeLoaded(scene);
    }

    public static void LoadLevel(string scene) { Ensure(scene); SceneManager.LoadScene(scene, LoadSceneMode.Single); }
    public static void LoadLevelAdditive(string scene) { Ensure(scene); SceneManager.LoadScene(scene, LoadSceneMode.Additive); }
    public static AsyncOperation LoadLevelAsync(string scene) { Ensure(scene); return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single); }
    public static AsyncOperation LoadLevelAdditiveAsync(string scene) { Ensure(scene); return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive); }
}
